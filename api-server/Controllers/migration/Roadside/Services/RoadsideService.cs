using api_server.AuditLogs;
using api_server.CompanyMap;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Training;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.Map;
using db_model.Roadside;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;

namespace api_server.Roadside
{
	public enum RoadsideOutcome { Done, Invalid, EventNotFound, OpenEventExists, EventChanged, OrderRefused }

	/// <summary>Errors for Invalid; the open event for OpenEventExists; Detail for OrderRefused.</summary>
	public sealed record RoadsideResult(RoadsideOutcome Outcome, RoadsideEventDto? Event = null, Dictionary<string, string[]>? Errors = null,
		int? OpenId = null, int? OpenNumber = null, string? Detail = null);

	public interface IRoadsideService
	{
		Task<RoadsideBoardDto> BoardAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RoadsideResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<RoadsideResult> CreateAsync(int companyId, int userId, RoadsideEventCreateDto request, CancellationToken cancellationToken);
		Task<RoadsideResult> AcknowledgeAsync(int companyId, int userId, int id, RoadsideStepDto request, CancellationToken cancellationToken);
		Task<RoadsideResult> DispatchAsync(int companyId, int userId, int id, RoadsideDispatchDto request, CancellationToken cancellationToken);
		Task<RoadsideResult> ResolveAsync(int companyId, int userId, int id, RoadsideResolveDto request, CancellationToken cancellationToken);
		Task<RoadsideResult> CancelAsync(int companyId, int userId, int id, RoadsideCancelDto request, CancellationToken cancellationToken);
		/// <summary>Null when there is no position to give, whatever the reason.</summary>
		Task<RoadsidePositionDto?> PositionAsync(int userId, int companyId, int assetId, CancellationToken cancellationToken);
	}

	public sealed class RoadsideService(IRepository repository, ICompanySettingsService settings, IWorkOrdersService workOrders, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IRoadsideService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the numbering of roadside events. The second key is the company id.</summary>
		private const int LockClass = 0x52445349; // "RDSI"
		// The maintenance order codes that have no name of their own: location 3 Roadside, repair type 3 Emergency.
		private const short RoadsideLocation = 3, EmergencyRepair = 3;

		private DateTime Now() => time.GetUtcNow().UtcDateTime;

		private async Task<TimeZoneInfo> ZoneAsync(int companyId, CancellationToken cancellationToken) =>
			AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));

		private IQueryable<RoadsideEvent> Events(int companyId) => repository.GetQueryable<RoadsideEvent>(e => e.CompanyId == companyId).AsNoTracking();

		/// <summary>The events of the vehicles the caller sees, and those where the caller is the driver.</summary>
		private IQueryable<RoadsideEvent> Seen(api_server.OrgAccess.OrgReach reach) =>
			access.Records(reach, Events(reach.CompanyId), e => (int?)e.CompanyAssetId, ownerId: e => e.DriverUserId);

		public async Task<RoadsideBoardDto> BoardAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var open = await Seen(reach).Where(e => e.StatusId <= RoadsideStatus.Dispatched).OrderByDescending(e => e.CreationDate).ThenByDescending(e => e.Id)
				.ToListAsync(cancellationToken);
			var zone = await ZoneAsync(companyId, cancellationToken);
			var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
			var from = today.AddDays(-29);
			var recent = await Seen(reach).Started(from, today, zone).Counted()
				.Select(e => new { e.CreationDate, e.AcknowledgedDate }).ToListAsync(cancellationToken);
			var responses = recent.Where(e => e.AcknowledgedDate != null).Select(e => (e.AcknowledgedDate!.Value - e.CreationDate).TotalMinutes).ToList();
			return new RoadsideBoardDto
			{
				Events = await DtosAsync(companyId, open, cancellationToken),
				ActiveNow = open.Count(e => e.StatusId == RoadsideStatus.Active),
				Dispatched = open.Count(e => e.StatusId == RoadsideStatus.Dispatched),
				Events30Days = recent.Count,
				EventsFrom = from,
				EventsTo = today,
				AverageResponseMinutes = responses.Count == 0 ? null : (int)Math.Round(responses.Average(), MidpointRounding.AwayFromZero),
			};
		}

		private async Task<List<RoadsideEventDto>> DtosAsync(int companyId, List<RoadsideEvent> events, CancellationToken cancellationToken)
		{
			if (events.Count == 0) return [];
			var names = await RoadsideNames.LoadAsync(repository, companyId, events, cancellationToken);
			var orderIds = events.Select(e => e.WorkOrderId).OfType<int>().Distinct().ToList();
			var orders = orderIds.Count == 0 ? [] : await repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && orderIds.Contains(o.Id)).AsNoTracking()
				.Select(o => new { o.Id, o.Number }).ToDictionaryAsync(o => o.Id, o => o.Number, cancellationToken);
			var assetIds = events.Select(e => e.CompanyAssetId).Distinct().ToList();
			var devices = await repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && assetIds.Contains(a.Id)).AsNoTracking()
				.Select(a => new { a.Id, a.GpsDeviceId }).ToDictionaryAsync(a => a.Id, a => a.GpsDeviceId, cancellationToken);

			return events.Select(e =>
			{
				var asset = names.Asset(e.CompanyAssetId);
				return new RoadsideEventDto
				{
					Id = e.Id, Number = e.Number, AssetId = e.CompanyAssetId, GpsDeviceId = devices.GetValueOrDefault(e.CompanyAssetId), AssetCode = asset?.Code ?? "", AssetName = asset?.Name,
					DriverUserId = e.DriverUserId, DriverName = names.User(e.DriverUserId), DriverPhone = e.DriverPhone, TypeId = e.TypeId, Location = e.Location,
					Latitude = e.Point?.Y, Longitude = e.Point?.X, MileMarker = e.MileMarker, CustomerJob = e.CustomerJob,
					WarningLights = e.WarningLights, ObjectInRoad = e.ObjectInRoad, LaneBlocked = e.LaneBlocked, Notes = e.Notes, StatusId = e.StatusId,
					Provider = e.Provider, ExpectedArrival = e.ExpectedArrival, WorkOrderId = e.WorkOrderId,
					WorkOrderNumber = e.WorkOrderId is int order && orders.TryGetValue(order, out var number) ? number : null,
					Cost = e.Cost, DowntimeMinutes = e.DowntimeMinutes, Outcome = e.Outcome, CancelReason = e.CancelReason,
					CreationDate = e.CreationDate, CreatedByName = names.User(e.CreatedByUserId),
					AcknowledgedDate = e.AcknowledgedDate, AcknowledgedByName = names.User(e.AcknowledgedByUserId),
					DispatchedDate = e.DispatchedDate, DispatchedByName = names.User(e.DispatchedByUserId),
					ResolvedDate = e.ResolvedDate, ResolvedByName = names.User(e.ResolvedByUserId),
					CancelledDate = e.CancelledDate, CancelledByName = names.User(e.CancelledByUserId),
					Version = WorkOrderRules.Version(e.LatestUpdate),
				};
			}).ToList();
		}

		public async Task<RoadsideResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var row = await Seen(reach).Where(e => e.Id == id).ToListAsync(cancellationToken);
			if (row.Count == 0) return new(RoadsideOutcome.EventNotFound);
			var dto = (await DtosAsync(companyId, row, cancellationToken))[0];
			dto.Files = await repository.GetQueryable<RoadsideEventFile>(f => f.EventId == id).AsNoTracking().OrderBy(f => f.Id)
				.Select(f => new RoadsideFileDto { Id = f.Id, KindId = f.KindId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes }).ToListAsync(cancellationToken);
			return new(RoadsideOutcome.Done, dto);
		}

		private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		private static void Length(Dictionary<string, string[]> errors, string field, string? value, int max)
		{
			if (value?.Trim().Length > max) errors[field] = [$"At most {max} characters."];
		}

		private Task<RoadsideEvent?> OpenOfAsync(int companyId, int assetId, CancellationToken cancellationToken) =>
			Events(companyId).Where(e => e.CompanyAssetId == assetId && e.StatusId <= RoadsideStatus.Dispatched).FirstOrDefaultAsync(cancellationToken);

		public async Task<RoadsideResult> CreateAsync(int companyId, int userId, RoadsideEventCreateDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var location = Text(request.Location);
			if (request.AssetId is not int assetId) errors["AssetId"] = ["Choose an asset."];
			else if (!await access.Vehicles(await access.ReachAsync(companyId, userId, cancellationToken), repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.Id == assetId && a.StatusId != AssetStatus.Sold)).AnyAsync(cancellationToken))
				errors["AssetId"] = ["That asset is not available."];
			if (request.TypeId is not short type || !RoadsideType.IsKnown(type)) errors["TypeId"] = ["Choose a type."];
			if (location == null) errors["Location"] = ["Enter the location."];
			if (request.Latitude == null != (request.Longitude == null)) errors["Latitude"] = ["Latitude and longitude go together."];
			else if (request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180) errors["Latitude"] = ["That is not a place on the map."];
			Length(errors, "Location", request.Location, RoadsideLimits.Location);
			Length(errors, "DriverPhone", request.DriverPhone, RoadsideLimits.Phone);
			Length(errors, "MileMarker", request.MileMarker, RoadsideLimits.MileMarker);
			Length(errors, "CustomerJob", request.CustomerJob, RoadsideLimits.CustomerJob);
			Length(errors, "Notes", request.Notes, RoadsideLimits.Notes);
			if (request.DriverUserId is int driver && (!(await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).Any(m => m.UserId == driver)
				|| !await access.SeesPersonAsync(await access.ReachAsync(companyId, userId, cancellationToken), driver, cancellationToken)))
				errors["DriverUserId"] = ["Choose a member of your company."];
			if (errors.Count > 0) return new(RoadsideOutcome.Invalid, Errors: errors);

			RoadsideResult result;
			try
			{
				result = await StockTransactions.RunAsync<RoadsideResult>(repository, async () =>
				{
					await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
					if (await OpenOfAsync(companyId, request.AssetId!.Value, cancellationToken) is { } open)
						return (new(RoadsideOutcome.OpenEventExists, OpenId: open.Id, OpenNumber: open.Number), false);
					var last = await Events(companyId).MaxAsync(e => (int?)e.Number, cancellationToken);
					var row = new RoadsideEvent
					{
						CompanyId = companyId, Number = last is int n ? n + 1 : RoadsideLimits.FirstNumber, CompanyAssetId = request.AssetId!.Value,
						DriverUserId = request.DriverUserId, DriverPhone = Text(request.DriverPhone), TypeId = request.TypeId!.Value, Location = location!,
						Point = request.Latitude is double lat && request.Longitude is double lon ? new Point(lon, lat) { SRID = 4326 } : null,
						MileMarker = Text(request.MileMarker), CustomerJob = Text(request.CustomerJob), WarningLights = request.WarningLights,
						ObjectInRoad = request.ObjectInRoad, LaneBlocked = request.LaneBlocked, Notes = Text(request.Notes), StatusId = RoadsideStatus.Active,
						CreationDate = Now(), CreatedByUserId = userId,
					};
					repository.Create(row);
					await repository.SaveAsync(cancellationToken);
					// The notices are saved with the event, so that neither is without the other.
					if (await RoadsideNotices.AddAsync(repository, row, cancellationToken)) await repository.SaveAsync(cancellationToken);
					return (new(RoadsideOutcome.Done, new RoadsideEventDto { Id = row.Id }), true);
				}, cancellationToken);
			}
			catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_roadside_event_OpenAsset" })
			{
				// The last guard: the same answer as the check under the lock.
				repository.DbContext.ChangeTracker.Clear();
				var open = await OpenOfAsync(companyId, request.AssetId!.Value, cancellationToken);
				return new(RoadsideOutcome.OpenEventExists, OpenId: open?.Id, OpenNumber: open?.Number);
			}
			return result.Outcome == RoadsideOutcome.Done ? await GetAsync(companyId, userId, result.Event!.Id, cancellationToken) : result;
		}

		/// <summary>
		/// One step of an event: the row is locked, then status and version are checked and <paramref name="apply"/> changes it. Nothing is saved unless
		/// the step is Done.
		/// </summary>
		private async Task<RoadsideResult> StepAsync(int companyId, int userId, int id, string? version, Func<short, bool> from, Func<RoadsideEvent, Task<RoadsideResult?>> apply,
			CancellationToken cancellationToken)
		{
			RoadsideResult result;
			try
			{
				result = await StockTransactions.RunAsync<RoadsideResult>(repository, async () =>
				{
					var locked = await repository.DbContext.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM roadside_event WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					var reach = await access.ReachAsync(companyId, userId, cancellationToken);
					if (locked.Count == 0 || !await Seen(reach).AnyAsync(e => e.Id == id, cancellationToken)) return (new(RoadsideOutcome.EventNotFound), false);
					var row = await repository.GetQueryable<RoadsideEvent>(e => e.Id == id && e.CompanyId == companyId).AsTracking().SingleAsync(cancellationToken);
					if (!from(row.StatusId) || WorkOrderRules.Version(row.LatestUpdate) != version?.Trim()) return (new(RoadsideOutcome.EventChanged), false);
					if (await apply(row) is { } refused) return (refused, false);
					await repository.SaveAsync(cancellationToken);
					return (new(RoadsideOutcome.Done), true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				result = new(RoadsideOutcome.EventChanged);
			}
			repository.DbContext.ChangeTracker.Clear();
			return result.Outcome == RoadsideOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		public Task<RoadsideResult> AcknowledgeAsync(int companyId, int userId, int id, RoadsideStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, status => status == RoadsideStatus.Active, row =>
			{
				row.StatusId = RoadsideStatus.Acknowledged;
				row.AcknowledgedDate = Now();
				row.AcknowledgedByUserId = userId;
				return Task.FromResult<RoadsideResult?>(null);
			}, cancellationToken);

		public async Task<RoadsideResult> DispatchAsync(int companyId, int userId, int id, RoadsideDispatchDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var provider = Text(request.Provider);
			if (provider == null) errors["Provider"] = ["Enter the provider."];
			Length(errors, "Provider", request.Provider, RoadsideLimits.Provider);
			if (request.ExpectedDate == null != (request.ExpectedTime == null)) errors["ExpectedDate"] = ["Enter both the date and the time."];
			DateTime? expected = null;
			if (request.ExpectedDate is { } date && request.ExpectedTime is { } clock)
			{
				if (date.Year is < 2000 or > 2100) errors["ExpectedDate"] = ["That date is not possible."];
				else
				{
					var zone = await ZoneAsync(companyId, cancellationToken);
					var local = date.ToDateTime(clock);
					// A time the clocks skip is read as the one an hour later.
					if (zone.IsInvalidTime(local)) local = local.AddHours(1);
					expected = TimeZoneInfo.ConvertTimeToUtc(local, zone);
					var started = await Seen(await access.ReachAsync(companyId, userId, cancellationToken)).Where(e => e.Id == id).Select(e => (DateTime?)e.CreationDate).SingleOrDefaultAsync(cancellationToken);
					// To the minute, as it is typed.
					if (started is { } start && expected < start.AddTicks(-(start.Ticks % TimeSpan.TicksPerMinute))) errors["ExpectedDate"] = ["The arrival cannot be before the start."];
				}
			}
			if (errors.Count > 0) return new(RoadsideOutcome.Invalid, Errors: errors);

			return await StepAsync(companyId, userId, id, request.Version, status => status is RoadsideStatus.Active or RoadsideStatus.Acknowledged, async row =>
			{
				if (request.CreateWorkOrder)
				{
					var title = $"Roadside RS-{row.Number}: {RoadsideType.Names[row.TypeId - 1]}";
					var (outcome, orderId) = await workOrders.CreateInTransactionAsync(companyId, userId, new WorkOrderCreateDto
					{
						AssetId = row.CompanyAssetId, Title = title, ServiceLocationId = RoadsideLocation,
						RepairTypeId = EmergencyRepair, Vendor = provider, Description = row.Notes,
					}, cancellationToken);
					if (outcome != WorkOrderOutcome.Done)
						return new(RoadsideOutcome.OrderRefused, Detail: outcome == WorkOrderOutcome.AssetSold
							? "The asset is sold, so no maintenance order can be made for it. Nothing was saved."
							: "The maintenance order could not be made. Nothing was saved.");
					row.WorkOrderId = orderId;
				}
				row.StatusId = RoadsideStatus.Dispatched;
				row.Provider = provider;
				row.ExpectedArrival = expected;
				row.DispatchedDate = Now();
				row.DispatchedByUserId = userId;
				return null;
			}, cancellationToken);
		}

		public async Task<RoadsideResult> ResolveAsync(int companyId, int userId, int id, RoadsideResolveDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			if (request.Cost is { } cost && (cost < 0 || cost > RoadsideLimits.MaxCost || decimal.Round(cost, 2) != cost)) errors["Cost"] = ["An amount of 0 or more, with at most 2 decimals."];
			if (request.DowntimeMinutes is not int minutes || minutes < 0 || minutes > RoadsideLimits.MaxDowntimeMinutes) errors["DowntimeMinutes"] = ["Enter the downtime in minutes."];
			Length(errors, "Outcome", request.Outcome, RoadsideLimits.Outcome);
			if (errors.Count > 0) return new(RoadsideOutcome.Invalid, Errors: errors);

			return await StepAsync(companyId, userId, id, request.Version, RoadsideStatus.IsOpen, row =>
			{
				row.StatusId = RoadsideStatus.Resolved;
				row.Cost = request.Cost;
				row.DowntimeMinutes = request.DowntimeMinutes;
				row.Outcome = Text(request.Outcome);
				row.ResolvedDate = Now();
				row.ResolvedByUserId = userId;
				return Task.FromResult<RoadsideResult?>(null);
			}, cancellationToken);
		}

		public async Task<RoadsideResult> CancelAsync(int companyId, int userId, int id, RoadsideCancelDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var reason = Text(request.Reason);
			if (reason == null) errors["Reason"] = ["Enter the reason."];
			Length(errors, "Reason", request.Reason, RoadsideLimits.Reason);
			if (errors.Count > 0) return new(RoadsideOutcome.Invalid, Errors: errors);

			return await StepAsync(companyId, userId, id, request.Version, RoadsideStatus.IsOpen, row =>
			{
				// A linked maintenance order stays as it is.
				row.StatusId = RoadsideStatus.Cancelled;
				row.CancelReason = reason;
				row.CancelledDate = Now();
				row.CancelledByUserId = userId;
				return Task.FromResult<RoadsideResult?>(null);
			}, cancellationToken);
		}

		public async Task<RoadsidePositionDto?> PositionAsync(int userId, int companyId, int assetId, CancellationToken cancellationToken)
		{
			if (await CompanyMapDeviceSetReader.CheckAccessAsync(repository, userId, companyId, cancellationToken) != CompanyMapAccess.Allowed) return null;
			var device = await access.Vehicles(await access.ReachAsync(companyId, userId, cancellationToken), repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.Id == assetId)).AsNoTracking().Select(a => a.GpsDeviceId).SingleOrDefaultAsync(cancellationToken);
			if (device is not int deviceId) return null;
			var members = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(repository, companyId, cancellationToken);
			var set = await CompanyMapDeviceSetReader.ReadAsync(repository, companyId, members, cancellationToken);
			if (!set.ActiveDeviceIds.Contains(deviceId) || set.HiddenDeviceIds.Contains(deviceId)) return null;
			var state = await repository.GetQueryable<GpsDeviceMapState>(s => s.GpsDeviceId == deviceId && s.StatusId == GpsDeviceMapStatus.Visible)
				.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (state == null) return null;
			var reported = await repository.GetQueryable<GpsDeviceStateData>(s => s.GpsDeviceId == deviceId).AsNoTracking().Select(s => s.LastLocationDeviceDate).SingleOrDefaultAsync(cancellationToken);
			return new RoadsidePositionDto { Latitude = state.Location.Y, Longitude = state.Location.X, Date = reported ?? state.LatestUpdate };
		}
	}
}
