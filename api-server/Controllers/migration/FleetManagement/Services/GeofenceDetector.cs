using System.Diagnostics;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Compares the current positions with the active zones and stores an event at each crossing. Safe with any number of servers on one database: a company is
	/// checked by the one holding its lock, what was seen is kept in the database, and a unique index allows each crossing once.
	/// Settings (with these defaults): <c>Geofences:DetectionEnabled</c> true, <c>Geofences:IntervalSeconds</c> 30.
	/// </summary>
	public sealed class GeofenceDetector(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<GeofenceDetector> logger) : BackgroundService
	{
		private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(10);

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			if (!configuration.GetValue("Geofences:DetectionEnabled", true)) return;
			var interval = TimeSpan.FromSeconds(Math.Max(5, configuration.GetValue("Geofences:IntervalSeconds", 30)));
			try
			{
				await Task.Delay(StartDelay, stoppingToken);
				while (!stoppingToken.IsCancellationRequested)
				{
					await RunOnceAsync(stoppingToken);
					await Task.Delay(interval, stoppingToken);
				}
			}
			catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
			{
			}
		}

		/// <summary>One check of every company with an active zone.</summary>
		private async Task RunOnceAsync(CancellationToken cancellationToken)
		{
			var clock = Stopwatch.StartNew();
			List<int> companyIds;
			try
			{
				using var scope = scopeFactory.CreateScope();
				companyIds = await scope.ServiceProvider.GetRequiredService<IRepository>()
					.GetQueryable<FleetGeofence>(g => g.IsActive).Select(g => g.CompanyId).Distinct().ToListAsync(cancellationToken);
			}
			catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
			{
				logger.LogError(ex, "Geofence check could not start");
				return;
			}

			var events = 0;
			foreach (var companyId in companyIds)
			{
				try
				{
					using var scope = scopeFactory.CreateScope();
					events += await CheckCompanyAsync(scope.ServiceProvider.GetRequiredService<IRepository>(), companyId, cancellationToken);
				}
				catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
				{
					// One company's failure does not stop the others or the host.
					logger.LogError(ex, "Geofence check of company {CompanyId} failed", companyId);
				}
			}
			if (companyIds.Count > 0)
				logger.LogDebug("Geofence check: {Companies} companies, {Events} events, {Milliseconds} ms", companyIds.Count, events, clock.ElapsedMilliseconds);
		}

		/// <summary>The number of events stored; 0 too when the company's lock is taken.</summary>
		private static async Task<int> CheckCompanyAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var events = 0;
			await GeofenceCompanyLock.RunAsync(repository, companyId, wait: false, async () =>
			{
				var db = repository.DbContext.Database;
				var devices = await GeofenceAssets.ShownDeviceIdsAsync(repository, companyId, cancellationToken);
				var latest = DateTime.UtcNow.AddMinutes(5);

				// The positions are copied once, so every step below sees the same ones while the feeders keep writing.
				await db.ExecuteSqlRawAsync("""
					CREATE TEMP TABLE geo_asset (asset_id int PRIMARY KEY, device_id int NOT NULL, asset_code text NOT NULL, driver_id int,
						location geometry, position_date timestamptz, usable boolean NOT NULL) ON COMMIT DROP;
					CREATE TEMP TABLE geo_pair (geofence_id int NOT NULL, asset_id int NOT NULL, device_id int NOT NULL, position_date timestamptz,
						usable boolean NOT NULL, inside boolean, PRIMARY KEY (geofence_id, asset_id)) ON COMMIT DROP;
					""", cancellationToken);
				await db.ExecuteSqlInterpolatedAsync($"""
					INSERT INTO geo_asset
					SELECT a."Id", a."GpsDeviceId", a."AssetCode", a."DriverUserId", m."Location", s."LastLocationDeviceDate",
						coalesce(s."LastLocationDeviceDate" <= {latest} AND NOT ST_IsEmpty(m."Location") AND NOT (ST_X(m."Location") = 0 AND ST_Y(m."Location") = 0), false)
					FROM asset_company_asset a
					JOIN gps_device_map_state m ON m."GpsDeviceId" = a."GpsDeviceId"
					LEFT JOIN gps_device_state_data s ON s."GpsDeviceId" = a."GpsDeviceId"
					WHERE a."CompanyId" = {companyId} AND a."StatusId" <> {AssetStatus.Sold} AND a."GpsDeviceId" = ANY({devices}) AND m."StatusId" = {GpsDeviceMapStatus.Visible}
					""", cancellationToken);
				await db.ExecuteSqlInterpolatedAsync($"""
					INSERT INTO geo_pair
					SELECT f."Id", e.asset_id, e.device_id, e.position_date, e.usable,
						CASE WHEN NOT e.usable THEN NULL
							WHEN f."ShapeId" = {FleetGeofenceShape.Circle} THEN ST_DWithin(f."Center"::geography, e.location::geography, f."RadiusMeters")
							ELSE ST_Covers(f."Area", e.location) END
					FROM fleet_geofence f
					JOIN geo_asset e ON f."AppliesToId" = {FleetGeofenceAppliesTo.All}
						OR (f."AppliesToId" = {FleetGeofenceAppliesTo.Group} AND EXISTS (SELECT 1 FROM fleet_group2company_asset l WHERE l."FleetGroupId" = f."FleetGroupId" AND l."CompanyAssetId" = e.asset_id))
						OR (f."AppliesToId" = {FleetGeofenceAppliesTo.Assets} AND EXISTS (SELECT 1 FROM fleet_geofence2company_asset c WHERE c."GeofenceId" = f."Id" AND c."CompanyAssetId" = e.asset_id))
					WHERE f."CompanyId" = {companyId} AND f."IsActive"
					""", cancellationToken);

				// Forget what left the scope or changed its device; it starts over when it comes back. A missing position alone keeps the state.
				await db.ExecuteSqlInterpolatedAsync($"""
					DELETE FROM fleet_geofence_state st USING fleet_geofence f
					WHERE f."Id" = st."GeofenceId" AND f."CompanyId" = {companyId}
						AND NOT EXISTS (SELECT 1 FROM geo_pair p WHERE p.geofence_id = st."GeofenceId" AND p.asset_id = st."CompanyAssetId" AND p.device_id = st."GpsDeviceId")
					""", cancellationToken);
				await db.ExecuteSqlInterpolatedAsync($"""
					DELETE FROM fleet_geofence_asset_position po USING asset_company_asset a
					WHERE a."Id" = po."CompanyAssetId" AND a."CompanyId" = {companyId}
						AND NOT EXISTS (SELECT 1 FROM geo_asset e WHERE e.asset_id = po."CompanyAssetId" AND e.device_id = po."GpsDeviceId")
					""", cancellationToken);

				// A crossing: only a position newer than the last one processed. The state changes also when the zone does not alert on that direction.
				events = await db.ExecuteSqlInterpolatedAsync($"""
					WITH crossed AS (
						UPDATE fleet_geofence_state st SET "IsInside" = p.inside
						FROM geo_pair p, fleet_geofence_asset_position po
						WHERE p.geofence_id = st."GeofenceId" AND p.asset_id = st."CompanyAssetId" AND po."CompanyAssetId" = p.asset_id
							AND p.usable AND p.position_date > po."PositionDate" AND st."IsInside" <> p.inside
						RETURNING st."GeofenceId" AS geofence_id, st."CompanyAssetId" AS asset_id, p.inside)
					INSERT INTO fleet_geofence_event ("CompanyId", "GeofenceId", "CompanyAssetId", "DriverUserId", "DirectionId", "IsAlert", "EventDate", "CreationDate", "GeofenceName", "AssetCode", "DriverName")
					SELECT f."CompanyId", f."Id", e.asset_id, e.driver_id,
						CASE WHEN c.inside THEN {FleetGeofenceDirection.Enter} ELSE {FleetGeofenceDirection.Exit} END,
						f."AlertOnId" = {FleetGeofenceAlertOn.EnterAlert}, e.position_date, now(), f."Name", e.asset_code, u."DisplayName"
					FROM crossed c
					JOIN fleet_geofence f ON f."Id" = c.geofence_id
					JOIN geo_asset e ON e.asset_id = c.asset_id
					LEFT JOIN "user" u ON u."Id" = e.driver_id
					WHERE (c.inside AND f."AlertOnId" <> {FleetGeofenceAlertOn.Exit})
						OR (NOT c.inside AND f."AlertOnId" IN ({FleetGeofenceAlertOn.EnterAndExit}, {FleetGeofenceAlertOn.Exit}))
					ON CONFLICT ("GeofenceId", "CompanyAssetId", "EventDate") DO NOTHING
					""", cancellationToken);

				// First sight: inside or outside, no event. Not from a position older than one already processed.
				await db.ExecuteSqlInterpolatedAsync($"""
					INSERT INTO fleet_geofence_state ("GeofenceId", "CompanyAssetId", "GpsDeviceId", "IsInside")
					SELECT p.geofence_id, p.asset_id, p.device_id, p.inside
					FROM geo_pair p
					LEFT JOIN fleet_geofence_asset_position po ON po."CompanyAssetId" = p.asset_id
					WHERE p.usable AND (po."Id" IS NULL OR p.position_date >= po."PositionDate")
					ON CONFLICT ("GeofenceId", "CompanyAssetId") DO NOTHING
					""", cancellationToken);
				await db.ExecuteSqlRawAsync("""
					INSERT INTO fleet_geofence_asset_position AS po ("CompanyAssetId", "GpsDeviceId", "PositionDate")
					SELECT asset_id, device_id, position_date FROM geo_asset WHERE usable
					ON CONFLICT ("CompanyAssetId") DO UPDATE SET "PositionDate" = EXCLUDED."PositionDate", "GpsDeviceId" = EXCLUDED."GpsDeviceId"
					WHERE po."PositionDate" < EXCLUDED."PositionDate"
					""", cancellationToken);
				return true;
			}, cancellationToken);
			return events;
		}
	}
}
