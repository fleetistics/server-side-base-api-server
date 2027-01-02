using api_server.CompanySettings;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;

namespace api_server.FleetManagement
{
	public enum GeofenceOutcome
	{
		Done,
		/// <summary>There is no such zone in the caller's company.</summary>
		GeofenceNotFound,
		/// <summary>There is no such fleet group in the caller's company.</summary>
		FleetGroupNotFound,
		/// <summary>A chosen asset is not the caller's company's.</summary>
		AssetNotFound,
		/// <summary>Someone else changed the zone while it was being saved.</summary>
		GeofenceChanged,
	}

	public sealed record GeofenceResult(GeofenceOutcome Outcome, FleetGeofenceDto? Value = null);

	public interface IGeofencesService
	{
		/// <summary>The company's zones by id, and the box around its assets' current positions.</summary>
		Task<FleetGeofenceListDto> ListAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>FleetGroupNotFound or AssetNotFound on failure.</summary>
		Task<GeofenceResult> CreateAsync(int companyId, FleetGeofenceCreateDto request, CancellationToken cancellationToken);

		/// <summary>GeofenceNotFound, FleetGroupNotFound, AssetNotFound or GeofenceChanged on failure.</summary>
		Task<GeofenceResult> PatchAsync(int companyId, int geofenceId, FleetGeofencePatchDto request, CancellationToken cancellationToken);

		/// <summary>GeofenceNotFound (also a repeated delete). The zone's events stay.</summary>
		Task<GeofenceOutcome> DeleteAsync(int companyId, int geofenceId, CancellationToken cancellationToken);

		/// <summary>Today's counts in the company's time zone and the latest events.</summary>
		Task<FleetGeofenceActivityDto> ActivityAsync(int companyId, int userId, string? show, CancellationToken cancellationToken);
	}

	public sealed class GeofencesService : IGeofencesService
	{
		private const int LatestEvents = 50;

		public GeofencesService(IRepository repository, ICompanySettingsService companySettings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time)
		{
			mAccess = access;
			mRepository = repository;
			mCompanySettings = companySettings;
			mTime = time;
		}

		public async Task<FleetGeofenceListDto> ListAsync(int companyId, CancellationToken cancellationToken)
		{
			var zones = await mRepository.GetQueryable<FleetGeofence>(g => g.CompanyId == companyId).AsNoTracking().OrderBy(g => g.Id).ToListAsync(cancellationToken);
			var links = await (from l in mRepository.GetQueryable<FleetGeofence2CompanyAsset>().AsNoTracking()
					join g in mRepository.GetQueryable<FleetGeofence>(g => g.CompanyId == companyId).AsNoTracking() on l.GeofenceId equals g.Id
					orderby l.CompanyAssetId
					select new { l.GeofenceId, l.CompanyAssetId })
				.ToListAsync(cancellationToken);
			var assets = links.ToLookup(l => l.GeofenceId, l => l.CompanyAssetId);
			return new FleetGeofenceListDto
			{
				Zones = zones.Select(z => ToDto(z, assets[z.Id])).ToList(),
				AssetBounds = await AssetBoundsAsync(companyId, cancellationToken),
			};
		}

		public async Task<GeofenceResult> CreateAsync(int companyId, FleetGeofenceCreateDto request, CancellationToken cancellationToken)
		{
			var result = new GeofenceResult(GeofenceOutcome.Done);
			try
			{
				await GeofenceCompanyLock.RunAsync(mRepository, companyId, wait: true, async () =>
				{
					var appliesTo = request.AppliesTo!;
					var assetIds = ChosenAssets(appliesTo);
					var refused = await CheckTargetsAsync(companyId, appliesTo, assetIds, cancellationToken);
					if (refused != GeofenceOutcome.Done)
					{
						result = new(refused);
						return false;
					}
					var zone = new FleetGeofence
					{
						CompanyId = companyId,
						Name = request.Name!.Trim(),
						TypeId = request.TypeId,
						AlertOnId = request.AlertOnId,
						IsActive = request.IsActive ?? true,
						AppliesToId = appliesTo.KindId,
						FleetGroupId = appliesTo.KindId == FleetGeofenceAppliesTo.Group ? appliesTo.FleetGroupId : null,
						CreationDate = mTime.GetUtcNow().UtcDateTime,
					};
					SetShape(zone, request.Geometry!);
					mRepository.Create(zone);
					await mRepository.SaveAsync(cancellationToken);
					foreach (var assetId in assetIds) mRepository.Create(new FleetGeofence2CompanyAsset { GeofenceId = zone.Id, CompanyAssetId = assetId });
					if (assetIds.Count > 0) await mRepository.SaveAsync(cancellationToken);
					result = new(GeofenceOutcome.Done, ToDto(zone, assetIds));
					return true;
				}, cancellationToken);
			}
			// The group was deleted between the check and the insert.
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(GeofenceOutcome.FleetGroupNotFound);
			}
			return result;
		}

		public async Task<GeofenceResult> PatchAsync(int companyId, int geofenceId, FleetGeofencePatchDto request, CancellationToken cancellationToken)
		{
			var result = new GeofenceResult(GeofenceOutcome.Done);
			try
			{
				await GeofenceCompanyLock.RunAsync(mRepository, companyId, wait: true, async () =>
				{
					var zone = await mRepository.GetQueryable<FleetGeofence>(g => g.Id == geofenceId && g.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
					if (zone == null)
					{
						result = new(GeofenceOutcome.GeofenceNotFound);
						return false;
					}
					var links = await mRepository.GetQueryable<FleetGeofence2CompanyAsset>(l => l.GeofenceId == geofenceId).ToListAsync(cancellationToken);
					var assetIds = links.Select(l => l.CompanyAssetId).Order().ToList();
					var startOver = false;

					if (request.Name.IsSet) zone.Name = request.Name.Value!.Trim();
					if (request.TypeId.IsSet) zone.TypeId = request.TypeId.Value!.Value;
					if (request.AlertOnId.IsSet && zone.AlertOnId != request.AlertOnId.Value)
					{
						zone.AlertOnId = request.AlertOnId.Value!.Value;
						startOver = true;
					}
					if (request.IsActive.IsSet && zone.IsActive != request.IsActive.Value)
					{
						zone.IsActive = request.IsActive.Value!.Value;
						startOver = true;
					}
					if (request.Geometry.IsSet && !SameShape(zone, request.Geometry.Value!))
					{
						SetShape(zone, request.Geometry.Value!);
						startOver = true;
					}
					if (request.AppliesTo.IsSet)
					{
						var appliesTo = request.AppliesTo.Value!;
						var chosen = ChosenAssets(appliesTo);
						var groupId = appliesTo.KindId == FleetGeofenceAppliesTo.Group ? appliesTo.FleetGroupId : null;
						if (zone.AppliesToId != appliesTo.KindId || zone.FleetGroupId != groupId || !assetIds.SequenceEqual(chosen))
						{
							var refused = await CheckTargetsAsync(companyId, appliesTo, chosen, cancellationToken);
							if (refused != GeofenceOutcome.Done)
							{
								result = new(refused);
								return false;
							}
							zone.AppliesToId = appliesTo.KindId;
							zone.FleetGroupId = groupId;
							foreach (var link in links.Where(l => !chosen.Contains(l.CompanyAssetId))) mRepository.DbContext.Remove(link);
							foreach (var assetId in chosen.Except(assetIds)) mRepository.Create(new FleetGeofence2CompanyAsset { GeofenceId = geofenceId, CompanyAssetId = assetId });
							assetIds = chosen;
							startOver = true;
						}
					}

					await mRepository.SaveAsync(cancellationToken);
					// The next position is a first sight again.
					if (startOver) await mRepository.GetQueryable<FleetGeofenceState>(s => s.GeofenceId == geofenceId).ExecuteDeleteAsync(cancellationToken);
					result = new(GeofenceOutcome.Done, ToDto(zone, assetIds));
					return true;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(GeofenceOutcome.GeofenceChanged);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(GeofenceOutcome.FleetGroupNotFound);
			}
			return result;
		}

		public async Task<GeofenceOutcome> DeleteAsync(int companyId, int geofenceId, CancellationToken cancellationToken)
		{
			var deleted = 0;
			await GeofenceCompanyLock.RunAsync(mRepository, companyId, wait: true, async () =>
			{
				deleted = await mRepository.GetQueryable<FleetGeofence>(g => g.Id == geofenceId && g.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
				return true;
			}, cancellationToken);
			return deleted == 0 ? GeofenceOutcome.GeofenceNotFound : GeofenceOutcome.Done;
		}

		public async Task<FleetGeofenceActivityDto> ActivityAsync(int companyId, int userId, string? show, CancellationToken cancellationToken)
		{
			var zoneId = await mCompanySettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var now = mTime.GetUtcNow();
			var today = CompanyToday.In(zoneId, now, out var known);
			if (!known) zoneId = "UTC";
			var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
			var start = StartOfDayUtc(today, zone);
			var end = StartOfDayUtc(today.AddDays(1), zone);

			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var events = mAccess.Records(reach, mRepository.GetQueryable<FleetGeofenceEvent>(e => e.CompanyId == companyId), e => (int?)e.CompanyAssetId).AsNoTracking();
			var todays = events.Where(e => e.EventDate >= start && e.EventDate < end);
			var counts = await todays.GroupBy(e => e.IsAlert).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var shown = show switch { "today" => todays, "alerts" => todays.Where(e => e.IsAlert), _ => events };
			var latest = await shown.OrderByDescending(e => e.EventDate).ThenByDescending(e => e.Id).Take(LatestEvents)
				.Select(e => new FleetGeofenceEventDto
				{
					Id = e.Id, EventDate = e.EventDate, DirectionId = e.DirectionId, IsAlert = e.IsAlert, AssetCode = e.AssetCode,
					DriverName = e.DriverName, GeofenceName = e.GeofenceName, GeofenceId = e.GeofenceId,
				})
				.ToListAsync(cancellationToken);
			return new FleetGeofenceActivityDto
			{
				TimeZoneId = zoneId,
				Today = today,
				EventsToday = counts.Sum(c => c.Count),
				AlertsToday = counts.Where(c => c.Key).Sum(c => c.Count),
				Events = latest,
			};
		}

		/// <summary>The first instant of the calendar day in the zone, also where daylight saving skips or repeats midnight.</summary>
		private static DateTime StartOfDayUtc(DateOnly day, TimeZoneInfo zone)
		{
			var local = day.ToDateTime(TimeOnly.MinValue);
			while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
			var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
			return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
		}

		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		private async Task<GeofenceBoundsDto?> AssetBoundsAsync(int companyId, CancellationToken cancellationToken)
		{
			var devices = await GeofenceAssets.ShownDeviceIdsAsync(mRepository, companyId, cancellationToken);
			var latest = mTime.GetUtcNow().UtcDateTime.AddMinutes(5);
			var points = await (from a in mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold).AsNoTracking()
					where a.GpsDeviceId != null && devices.Contains(a.GpsDeviceId.Value)
					join m in mRepository.GetQueryable<GpsDeviceMapState>(m => m.StatusId == GpsDeviceMapStatus.Visible).AsNoTracking() on a.GpsDeviceId equals (int?)m.GpsDeviceId
					join s in mRepository.GetQueryable<GpsDeviceStateData>().AsNoTracking() on m.GpsDeviceId equals s.GpsDeviceId
					where s.LastLocationDeviceDate != null && s.LastLocationDeviceDate <= latest
					select m.Location)
				.ToListAsync(cancellationToken);
			var usable = points.Where(p => !p.IsEmpty && (p.X != 0 || p.Y != 0)).ToList();
			return usable.Count == 0 ? null : new GeofenceBoundsDto
			{
				West = usable.Min(p => p.X), South = usable.Min(p => p.Y), East = usable.Max(p => p.X), North = usable.Max(p => p.Y),
			};
		}

		private async Task<GeofenceOutcome> CheckTargetsAsync(int companyId, GeofenceAppliesToDto appliesTo, List<int> assetIds, CancellationToken cancellationToken)
		{
			if (appliesTo.KindId == FleetGeofenceAppliesTo.Group
				&& !await mRepository.GetQueryable<FleetGroup>(g => g.Id == appliesTo.FleetGroupId && g.CompanyId == companyId).AnyAsync(cancellationToken))
				return GeofenceOutcome.FleetGroupNotFound;
			if (assetIds.Count > 0
				&& await mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && assetIds.Contains(a.Id)).CountAsync(cancellationToken) != assetIds.Count)
				return GeofenceOutcome.AssetNotFound;
			return GeofenceOutcome.Done;
		}

		private static List<int> ChosenAssets(GeofenceAppliesToDto appliesTo) =>
			appliesTo.KindId == FleetGeofenceAppliesTo.Assets ? appliesTo.AssetIds!.Distinct().Order().ToList() : [];

		private static void SetShape(FleetGeofence zone, GeofenceGeometryDto geometry)
		{
			zone.ShapeId = geometry.ShapeId;
			var circle = geometry.ShapeId == FleetGeofenceShape.Circle;
			zone.Center = circle ? new Point(geometry.Center!.Longitude, geometry.Center.Latitude) { SRID = 4326 } : null;
			zone.RadiusMeters = circle ? geometry.RadiusMeters : null;
			zone.Area = circle ? null : new Polygon(new LinearRing(GeofenceRules.Ring(geometry.Points!))) { SRID = 4326 };
		}

		private static bool SameShape(FleetGeofence zone, GeofenceGeometryDto geometry)
		{
			if (zone.ShapeId != geometry.ShapeId) return false;
			if (geometry.ShapeId == FleetGeofenceShape.Circle)
				return zone.Center!.X == geometry.Center!.Longitude && zone.Center.Y == geometry.Center.Latitude && zone.RadiusMeters == geometry.RadiusMeters;
			var ring = GeofenceRules.Ring(geometry.Points!);
			var stored = zone.Area!.ExteriorRing.Coordinates;
			return ring.Length == stored.Length && ring.Zip(stored).All(p => p.First.Equals2D(p.Second));
		}

		private static FleetGeofenceDto ToDto(FleetGeofence z, IEnumerable<int> assetIds) => new()
		{
			Id = z.Id,
			Name = z.Name,
			TypeId = z.TypeId,
			AlertOnId = z.AlertOnId,
			IsActive = z.IsActive,
			Geometry = z.ShapeId == FleetGeofenceShape.Circle
				? new() { ShapeId = z.ShapeId, Center = new() { Longitude = z.Center!.X, Latitude = z.Center.Y }, RadiusMeters = z.RadiusMeters }
				: new() { ShapeId = z.ShapeId, Points = z.Area!.ExteriorRing.Coordinates.SkipLast(1).Select(c => (GeofencePointDto?)new GeofencePointDto { Longitude = c.X, Latitude = c.Y }).ToList() },
			AppliesTo = new()
			{
				KindId = z.AppliesToId,
				FleetGroupId = z.FleetGroupId,
				AssetIds = z.AppliesToId == FleetGeofenceAppliesTo.Assets ? assetIds.ToList() : null,
			},
		};

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mCompanySettings;
		private readonly TimeProvider mTime;
	}
}
