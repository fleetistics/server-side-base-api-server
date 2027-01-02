using api_server.Assets;
using api_server.FleetAssets;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum ServiceScheduleOutcome
	{
		Done,
		/// <summary>There is no such schedule in the caller's company.</summary>
		ServiceScheduleNotFound,
		/// <summary>There is no such asset in the caller's company.</summary>
		AssetNotFound,
		/// <summary>A new schedule for a Sold asset.</summary>
		AssetSold,
		/// <summary>Someone else changed the schedule since it was loaded.</summary>
		ServiceScheduleChanged,
		/// <summary>No order can be generated for an inactive service.</summary>
		ServiceInactive,
		/// <summary>The service is already on an open order.</summary>
		ServiceAlreadyOrdered,
		/// <summary>Fields are not valid; see the errors.</summary>
		ValidationFailed,
	}

	public sealed record ServiceScheduleResult(ServiceScheduleOutcome Outcome, ServiceScheduleDto? Value = null, Dictionary<string, string[]>? Errors = null);

	public sealed record ServiceOrderOptionsResult(ServiceScheduleOutcome Outcome, ServiceOrderOptionsDto? Value = null, string? Detail = null);

	/// <summary>View: pending (default), ordered or inactive. Due: overdue or week, for pending only.</summary>
	public sealed record ServiceScheduleQuery(string? View = null, string? Due = null, string? Search = null, string? Sort = null, bool Descending = false);

	/// <summary>A schedule of an asset that is not Sold, with what is due.</summary>
	public sealed record ServiceScheduleState(FleetServiceSchedule Schedule, string AssetCode, int? OpenOrderId, int? OpenOrderNumber, ServiceDueResult Due)
	{
		public bool IsOrdered => OpenOrderId != null;
		/// <summary>Active and not on an open order.</summary>
		public bool IsPending => Schedule.IsActive && !IsOrdered;
	}

	public interface IServiceSchedulesService
	{
		/// <summary>Every schedule of the company's assets that are not Sold, unordered; with an asset, only its schedules.</summary>
		Task<List<ServiceScheduleState>> StatesAsync(int companyId, int? userId, int? assetId, CancellationToken cancellationToken);

		Task<ServiceSchedulePageDto> ListAsync(int companyId, int userId, ServiceScheduleQuery query, int page, int pageSize, CancellationToken cancellationToken);

		/// <summary>All matching rows, never cut off.</summary>
		Task<ServiceScheduleExportDto> ExportAsync(int companyId, int userId, ServiceScheduleQuery query, CancellationToken cancellationToken);

		Task<ServiceScheduleResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);

		/// <summary>What Generate Order offers for one pending service.</summary>
		Task<ServiceOrderOptionsResult> OrderOptionsAsync(int companyId, int userId, int id, CancellationToken cancellationToken);

		Task<ServiceScheduleResult> CreateAsync(int companyId, int userId, ServiceScheduleCreateDto request, CancellationToken cancellationToken);

		Task<ServiceScheduleResult> PatchAsync(int companyId, int userId, int id, ServiceSchedulePatchDto request, CancellationToken cancellationToken);
	}

	public sealed class ServiceSchedulesService : IServiceSchedulesService
	{
		public ServiceSchedulesService(IRepository repository, IFleetAssetsService fleetAssets, api_server.OrgAccess.IOrgAccessService access, TimeProvider time)
		{
			mAccess = access;
			mRepository = repository;
			mFleetAssets = fleetAssets;
			mTime = time;
		}

		public async Task<List<ServiceScheduleState>> StatesAsync(int companyId, int? userId, int? assetId, CancellationToken cancellationToken)
		{
			var schedules = (await SeenAsync(companyId, userId, cancellationToken)).AsNoTracking();
			if (assetId != null) schedules = schedules.Where(s => s.CompanyAssetId == assetId);
			var rows = await (from s in schedules
				join a in mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold).AsNoTracking() on s.CompanyAssetId equals a.Id
				join l in mRepository.GetQueryable<FleetWorkOrderService>(l => l.IsOpen).AsNoTracking() on s.Id equals l.ScheduleId into links
				from l in links.DefaultIfEmpty()
				join o in mRepository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId).AsNoTracking() on (int?)l.WorkOrderId equals (int?)o.Id into orders
				from o in orders.DefaultIfEmpty()
				select new { Schedule = s, a.AssetCode, a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate, OrderId = (int?)o.Id, OrderNumber = (int?)o.Number })
				.ToListAsync(cancellationToken);
			if (rows.Count == 0) return [];

			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(AssetId: assetId, ExcludeSold: true), cancellationToken);
			return rows.Select(r =>
			{
				var device = readings.ByAsset.GetValueOrDefault(r.Schedule.CompanyAssetId);
				var odometer = AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, r.ManualOdometerMeters, r.MeterReadingDate).Value;
				var engine = AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, r.ManualEngineSeconds, r.MeterReadingDate).Value;
				return new ServiceScheduleState(r.Schedule, r.AssetCode, r.OrderId, r.OrderNumber, ServiceDue.Calculate(r.Schedule, odometer, engine, readings.Today));
			}).ToList();
		}

		public async Task<ServiceSchedulePageDto> ListAsync(int companyId, int userId, ServiceScheduleQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			var states = await StatesAsync(companyId, userId, null, cancellationToken);
			var matching = Matching(states, query).ToList();
			var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
			return new ServiceSchedulePageDto
			{
				Items = matching.Skip(skip).Take(pageSize).Select(ToRow).ToList(),
				TotalMatching = matching.Count,
				OverdueCount = states.Count(s => s.IsPending && s.Due.State == ServiceDueState.Overdue),
				DueWeekCount = states.Count(s => s.IsPending && s.Due.State == ServiceDueState.Week),
			};
		}

		public async Task<ServiceScheduleExportDto> ExportAsync(int companyId, int userId, ServiceScheduleQuery query, CancellationToken cancellationToken) =>
			new() { Items = Matching(await StatesAsync(companyId, userId, null, cancellationToken), query).Select(ToRow).ToList() };

		private static IEnumerable<ServiceScheduleState> Matching(List<ServiceScheduleState> states, ServiceScheduleQuery query)
		{
			IEnumerable<ServiceScheduleState> rows = query.View?.ToLowerInvariant() switch
			{
				"ordered" => states.Where(s => s.IsOrdered),
				"inactive" => states.Where(s => !s.Schedule.IsActive && !s.IsOrdered),
				_ => states.Where(s => s.IsPending),
			};
			if (query.View?.ToLowerInvariant() is not ("ordered" or "inactive"))
				rows = query.Due?.ToLowerInvariant() switch
				{
					"overdue" => rows.Where(s => s.Due.State == ServiceDueState.Overdue),
					"week" => rows.Where(s => s.Due.State == ServiceDueState.Week),
					_ => rows,
				};
			if (WorkOrderRules.Text(query.Search) is { } term)
				rows = rows.Where(s => $"S-{s.Schedule.Number}".Contains(term, StringComparison.OrdinalIgnoreCase)
					|| s.AssetCode.Contains(term, StringComparison.OrdinalIgnoreCase)
					|| s.Schedule.Task.Contains(term, StringComparison.OrdinalIgnoreCase));
			return Sorted(rows, query.Sort, query.Descending);
		}

		// Every sort ends in the default order, so equal values keep the most urgent first. A missing reading is last by due date in both directions.
		private static IEnumerable<ServiceScheduleState> Sorted(IEnumerable<ServiceScheduleState> rows, string? sort, bool descending)
		{
			var byDefault = ServiceDue.InOrder(rows, s => s.Due.Urgency, s => s.Schedule.PriorityId, s => s.Schedule.Number).ToList();
			// OrderBy is stable.
			IEnumerable<ServiceScheduleState> By<TKey>(Func<ServiceScheduleState, TKey> key, IComparer<TKey>? comparer = null) =>
				descending ? byDefault.OrderByDescending(key, comparer) : byDefault.OrderBy(key, comparer);
			return sort?.ToLowerInvariant() switch
			{
				"number" => By(s => s.Schedule.Number),
				"asset" => By(s => s.AssetCode, StringComparer.OrdinalIgnoreCase),
				"task" => By(s => s.Schedule.Task, StringComparer.OrdinalIgnoreCase),
				"trigger" => By(s => s.Due.Trigger),
				"priority" => By(s => s.Schedule.PriorityId),
				_ => descending
					? byDefault.OrderBy(s => s.Due.State == ServiceDueState.NoReading).ThenByDescending(s => s.Due.Urgency)
					: byDefault,
			};
		}

		private static ServiceScheduleRowDto ToRow(ServiceScheduleState state)
		{
			var s = state.Schedule;
			var due = state.Due;
			return new ServiceScheduleRowDto
			{
				Id = s.Id, Number = s.Number, AssetId = s.CompanyAssetId, AssetCode = state.AssetCode, Task = s.Task, CategoryId = s.CategoryId, PriorityId = s.PriorityId,
				EstimatedHours = s.EstimatedHours, IsActive = s.IsActive, State = (short)due.State, Trigger = (short)due.Trigger, DueDate = due.DueDate, DaysLeft = due.DaysLeft,
				RemainingMeters = due.RemainingMeters, RemainingEngineSeconds = due.RemainingEngineSeconds, NoOdometer = due.NoOdometer, NoEngine = due.NoEngine,
				OdometerKept = s.OdometerKept, EngineKept = s.EngineKept, OpenOrderId = state.OpenOrderId, OpenOrderNumber = state.OpenOrderNumber,
				Version = WorkOrderRules.Version(s.LatestUpdate),
			};
		}

		public async Task<ServiceScheduleResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var s = await (await SeenAsync(companyId, userId, cancellationToken)).Where(s => s.Id == id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (s == null) return new(ServiceScheduleOutcome.ServiceScheduleNotFound);
			var assetCode = await mRepository.GetQueryable<CompanyAsset>(a => a.Id == s.CompanyAssetId).AsNoTracking().Select(a => a.AssetCode).SingleAsync(cancellationToken);
			var order = await (from l in mRepository.GetQueryable<FleetWorkOrderService>(l => l.ScheduleId == id && l.IsOpen).AsNoTracking()
				join o in mRepository.GetQueryable<FleetWorkOrder>().AsNoTracking() on l.WorkOrderId equals o.Id
				select new { o.Id, o.Number }).SingleOrDefaultAsync(cancellationToken);
			return new(ServiceScheduleOutcome.Done, new ServiceScheduleDto
			{
				Id = s.Id, Number = s.Number, AssetId = s.CompanyAssetId, AssetCode = assetCode, Task = s.Task, CategoryId = s.CategoryId, PriorityId = s.PriorityId,
				EstimatedHours = s.EstimatedHours, IsActive = s.IsActive, TimeValue = s.TimeValue, TimeUnitId = s.TimeUnitId, DistanceIntervalMeters = s.DistanceIntervalMeters,
				EngineIntervalSeconds = s.EngineIntervalSeconds, LastServiceDate = s.LastServiceDate, LastServiceMeters = s.LastServiceMeters,
				LastServiceEngineSeconds = s.LastServiceEngineSeconds, OdometerKept = s.OdometerKept, EngineKept = s.EngineKept,
				OpenOrderId = order?.Id, OpenOrderNumber = order?.Number, Version = WorkOrderRules.Version(s.LatestUpdate),
			});
		}

		public async Task<ServiceOrderOptionsResult> OrderOptionsAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var assetId = await (await SeenAsync(companyId, userId, cancellationToken)).Where(s => s.Id == id).AsNoTracking()
				.Select(s => (int?)s.CompanyAssetId).SingleOrDefaultAsync(cancellationToken);
			if (assetId == null) return new(ServiceScheduleOutcome.ServiceScheduleNotFound);
			var states = await StatesAsync(companyId, userId, assetId, cancellationToken);
			// None at all: the asset is Sold.
			var chosen = states.SingleOrDefault(s => s.Schedule.Id == id);
			if (chosen == null) return new(ServiceScheduleOutcome.AssetSold);
			if (chosen.IsOrdered) return new(ServiceScheduleOutcome.ServiceAlreadyOrdered, Detail: $"S-{chosen.Schedule.Number} is already on WO-{chosen.OpenOrderNumber}.");
			if (!chosen.Schedule.IsActive) return new(ServiceScheduleOutcome.ServiceInactive);

			var orders = await (from o in mRepository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && o.CompanyAssetId == assetId
					&& (o.StatusId == WorkOrderStatus.Draft || o.StatusId == WorkOrderStatus.Approved)).AsNoTracking()
				join u in mRepository.GetQueryable<User>().AsNoTracking() on o.AssigneeUserId equals (int?)u.Id into users
				from u in users.DefaultIfEmpty()
				orderby o.Number descending
				select new
				{
					o.Id, o.Number, o.Title, o.StatusId, o.PriorityId, AssigneeName = u == null ? null : u.DisplayName, o.LatestUpdate,
					ServiceCount = mRepository.DbContext.Set<FleetWorkOrderService>().Count(l => l.WorkOrderId == o.Id),
				}).ToListAsync(cancellationToken);
			return new(ServiceScheduleOutcome.Done, new ServiceOrderOptionsDto
			{
				Service = ToRow(chosen),
				Others = ServiceDue.InOrder(states.Where(s => s.IsPending && s.Schedule.Id != id), s => s.Due.Urgency, s => s.Schedule.PriorityId, s => s.Schedule.Number).Select(ToRow).ToList(),
				Orders = orders.Select(o => new ServiceOrderChoiceDto
				{
					Id = o.Id, Number = o.Number, Title = o.Title, StatusId = o.StatusId, PriorityId = o.PriorityId, AssigneeName = o.AssigneeName,
					ServiceCount = o.ServiceCount, Version = WorkOrderRules.Version(o.LatestUpdate),
				}).ToList(),
			});
		}

		public async Task<ServiceScheduleResult> CreateAsync(int companyId, int userId, ServiceScheduleCreateDto request, CancellationToken cancellationToken)
		{
			if (request.AssetId is not { } assetId || assetId <= 0) return Invalid("AssetId", "Choose an asset.");
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var status = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.Id == assetId)).AsNoTracking()
				.Select(a => (short?)a.StatusId).SingleOrDefaultAsync(cancellationToken);
			if (status == null) return new(ServiceScheduleOutcome.AssetNotFound);
			if (status == AssetStatus.Sold) return new(ServiceScheduleOutcome.AssetSold);

			var schedule = new FleetServiceSchedule
			{
				CompanyId = companyId, CompanyAssetId = assetId, CreatedByUserId = userId, Task = WorkOrderRules.Text(request.Task) ?? "", CategoryId = request.CategoryId,
				PriorityId = request.PriorityId ?? WorkOrderPriority.Medium, EstimatedHours = request.EstimatedHours, IsActive = request.IsActive ?? true,
				TimeValue = request.TimeValue, TimeUnitId = request.TimeValue == null ? null : request.TimeUnitId, DistanceIntervalMeters = request.DistanceIntervalMeters,
				EngineIntervalSeconds = request.EngineIntervalSeconds, LastServiceDate = request.LastServiceDate, LastServiceMeters = request.LastServiceMeters,
				LastServiceEngineSeconds = request.LastServiceEngineSeconds, Revision = 1, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			var errors = ServiceScheduleRules.Check(schedule, await TodayAsync(companyId, assetId, cancellationToken), dateChanged: true);
			if (errors.Count > 0) return new(ServiceScheduleOutcome.ValidationFailed, Errors: errors);

			var db = mRepository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				schedule.Id = 0;
				schedule.Number = await NextNumberAsync(companyId, cancellationToken);
				mRepository.Create(schedule);
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return await GetAsync(companyId, userId, schedule.Id, cancellationToken);
		}

		public async Task<ServiceScheduleResult> PatchAsync(int companyId, int userId, int id, ServiceSchedulePatchDto request, CancellationToken cancellationToken)
		{
			if (string.IsNullOrWhiteSpace(request.Version)) return Invalid("Version", "Version is required and must be the Version of the schedule as loaded.");
			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var s = await (await SeenAsync(companyId, userId, cancellationToken)).Where(s => s.Id == id).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (s == null) return new(ServiceScheduleOutcome.ServiceScheduleNotFound);
			if (WorkOrderRules.Version(s.LatestUpdate) != request.Version.Trim()) return new(ServiceScheduleOutcome.ServiceScheduleChanged);

			var before = Fields(s);
			var (date, meters, seconds) = (s.LastServiceDate, s.LastServiceMeters, s.LastServiceEngineSeconds);
			if (request.Task.IsSet) s.Task = WorkOrderRules.Text(request.Task.Value) ?? "";
			if (request.CategoryId.IsSet) s.CategoryId = request.CategoryId.Value;
			if (request.PriorityId.IsSet) s.PriorityId = request.PriorityId.Value;
			if (request.EstimatedHours.IsSet) s.EstimatedHours = request.EstimatedHours.Value;
			if (request.IsActive.IsSet) s.IsActive = request.IsActive.Value;
			if (request.TimeValue.IsSet) s.TimeValue = request.TimeValue.Value;
			if (request.TimeUnitId.IsSet) s.TimeUnitId = request.TimeUnitId.Value;
			if (s.TimeValue == null) s.TimeUnitId = null;
			if (request.DistanceIntervalMeters.IsSet) s.DistanceIntervalMeters = request.DistanceIntervalMeters.Value;
			if (request.EngineIntervalSeconds.IsSet) s.EngineIntervalSeconds = request.EngineIntervalSeconds.Value;
			if (request.LastServiceDate.IsSet) s.LastServiceDate = request.LastServiceDate.Value;
			if (request.LastServiceMeters.IsSet) s.LastServiceMeters = request.LastServiceMeters.Value;
			if (request.LastServiceEngineSeconds.IsSet) s.LastServiceEngineSeconds = request.LastServiceEngineSeconds.Value;

			// A reading typed in the window is a new starting point.
			if (s.LastServiceMeters != meters || s.DistanceIntervalMeters == null) s.OdometerKept = false;
			if (s.LastServiceEngineSeconds != seconds || s.EngineIntervalSeconds == null) s.EngineKept = false;

			var errors = ServiceScheduleRules.Check(s, await TodayAsync(companyId, s.CompanyAssetId, cancellationToken), dateChanged: s.LastServiceDate != date);
			if (errors.Count > 0)
			{
				db.ChangeTracker.Clear();
				return new(ServiceScheduleOutcome.ValidationFailed, Errors: errors);
			}
			// Activating or deactivating alone does not make it an edited schedule.
			if (!Fields(s).Equals(before)) s.Revision++;
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return new(ServiceScheduleOutcome.ServiceScheduleChanged);
			}
			db.ChangeTracker.Clear();
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		// Everything the window edits, without IsActive.
		private static object Fields(FleetServiceSchedule s) => (s.Task, s.CategoryId, s.PriorityId, s.EstimatedHours, s.TimeValue, s.TimeUnitId, s.DistanceIntervalMeters,
			s.EngineIntervalSeconds, s.LastServiceDate, s.LastServiceMeters, s.LastServiceEngineSeconds);

		private async Task<DateOnly> TodayAsync(int companyId, int assetId, CancellationToken cancellationToken) =>
			(await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(AssetId: assetId), cancellationToken)).Today;

		private static ServiceScheduleResult Invalid(string field, string text) =>
			new(ServiceScheduleOutcome.ValidationFailed, Errors: new Dictionary<string, string[]> { [field] = [text] });

		// The counter row stays locked until the transaction ends.
		private async Task<int> NextNumberAsync(int companyId, CancellationToken cancellationToken) =>
			(await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO fleet_service_schedule_counter ("CompanyId", "LastNumber")
				VALUES ({companyId}, {ServiceScheduleLimits.FirstNumber})
				ON CONFLICT ("CompanyId") DO UPDATE SET "LastNumber" = fleet_service_schedule_counter."LastNumber" + 1
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken)).Single();

		private readonly IRepository mRepository;
		private readonly IFleetAssetsService mFleetAssets;
		private readonly TimeProvider mTime;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		/// <summary>The schedules of the assets the person sees. Without a person (a background check) the whole company's.</summary>
		private async Task<IQueryable<FleetServiceSchedule>> SeenAsync(int companyId, int? userId, CancellationToken cancellationToken)
		{
			var rows = mRepository.GetQueryable<FleetServiceSchedule>(s => s.CompanyId == companyId);
			if (userId is not { } user) return rows;
			return mAccess.Records(await mAccess.ReachAsync(companyId, user, cancellationToken), rows, s => (int?)s.CompanyAssetId);
		}
	}
}
