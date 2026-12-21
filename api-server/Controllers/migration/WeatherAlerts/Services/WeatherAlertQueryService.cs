using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using api_server.CompanyMap;
using db_model.MapIcons;
using db_model.WeatherAlerts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.Simplify;

namespace api_server.WeatherAlerts
{
	public enum WeatherAlertQueryOutcome { Done, NotModified, Forbidden, CompanyUnavailable, NotFound }

	public sealed record WeatherAlertQueryResult<T>(WeatherAlertQueryOutcome Outcome, T? Value = default, string? Version = null);

	/// <summary>A GeoJSON body, already serialised. <see cref="Immutable"/> says the answer for this address never changes (a versioned area).</summary>
	public sealed record WeatherAlertGeoJson(byte[] Body, bool Immutable);

	public interface IWeatherAlertQueryService
	{
		/// <summary>Kinds, levels and severities. Open to every signed-in user (static data); <c>NotModified</c> when <paramref name="knownVersion"/> is the current one.</summary>
		Task<WeatherAlertQueryResult<WeatherAlertRefsDto>> GetRefsAsync(string? knownVersion, CancellationToken cancellationToken);

		/// <summary>One GeoJSON FeatureCollection of the simplified area of every active alert (properties <c>id</c> and <c>areaVersion</c> only).</summary>
		Task<WeatherAlertQueryResult<WeatherAlertGeoJson>> GetAreasAsync(int userId, int companyId, bool includeMarine, string? knownVersion, CancellationToken cancellationToken);

		/// <summary>The full area of one alert as GeoJSON, simplified further when it is very large. <paramref name="version"/> is the <c>areaVersion</c> the client asks for.</summary>
		Task<WeatherAlertQueryResult<WeatherAlertGeoJson>> GetAreaAsync(int userId, int companyId, int alertId, int? version, CancellationToken cancellationToken);

		Task<WeatherAlertQueryResult<WeatherAlertDetailsDto>> GetDetailsAsync(int userId, int companyId, int alertId, CancellationToken cancellationToken);
	}

	/// <summary>The read side of the weather alerts for the portal's map (companyMapWeather_v2_plan.md S4 refs, S5). Reads only; the feeder is the writer.</summary>
	public sealed class WeatherAlertQueryService(IRepository repository, TimeProvider time) : IWeatherAlertQueryService
	{
		/// <summary>An area with more vertices than this is simplified to <see cref="LargeAreaTolerance"/> degrees (about 100 m) for the single-alert request.</summary>
		public const int LargeAreaVertices = 20_000;
		public const double LargeAreaTolerance = 0.001;
		/// <summary>Vehicles that left an alert stay in its details this long.</summary>
		public static readonly TimeSpan RecentLeaverWindow = TimeSpan.FromHours(24);

		/// <summary>Level colours (the table has no colour column).</summary>
		private static readonly Dictionary<short, string> LevelColours = new()
		{
			[WeatherAlertLevel.Emergency] = "#B71C1C",
			[WeatherAlertLevel.Warning] = "#E53935",
			[WeatherAlertLevel.Watch] = "#FB8C00",
			[WeatherAlertLevel.Advisory] = "#FDD835",
			[WeatherAlertLevel.Statement] = "#29B6F6",
			[WeatherAlertLevel.Other] = "#9E9E9E",
		};
		private const string UnknownLevelColour = "#9E9E9E";

		public async Task<WeatherAlertQueryResult<WeatherAlertRefsDto>> GetRefsAsync(string? knownVersion, CancellationToken cancellationToken)
		{
			var kinds = await repository.GetQueryable<WeatherAlertEventKind>(k => k.StatusId == WeatherAlertEventKindStatus.Active).AsNoTracking().OrderBy(k => k.Id)
				.Select(k => new WeatherAlertKindRefDto { Id = k.Id, Name = k.Name, ToolTip = k.ToolTip, MapIconKindId = k.MapIconKindId }).ToListAsync(cancellationToken);
			var levels = await repository.GetQueryable<WeatherAlertLevel>().AsNoTracking().OrderBy(l => l.Id)
				.Select(l => new { l.Id, l.Name }).ToListAsync(cancellationToken);
			// The map icon keys come from the catalog tables, so a database where the icon catalog is not applied yet sends the ids it has and no keys.
			var iconKindKeys = (await repository.GetQueryable<MapIconKind>(k => k.CategoryId == MapIconCategory.Weather).AsNoTracking()
				.Select(k => new { k.Id, k.Key }).ToListAsync(cancellationToken)).ToDictionary(k => k.Id, k => k.Key);
			var iconStateKeys = (await repository.GetQueryable<MapIconState>(s => s.CategoryId == MapIconCategory.Weather).AsNoTracking()
				.Select(s => new { s.Id, s.Key }).ToListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Key);
			foreach (var kind in kinds)
			{
				kind.MapIconKindKey = kind.MapIconKindId is { } kindId ? iconKindKeys.GetValueOrDefault(kindId) : null;
			}
			var severities = await repository.GetQueryable<WeatherAlertSeverity>().AsNoTracking().OrderBy(s => s.Id)
				.Select(s => new WeatherAlertSeverityRefDto { Id = s.Id, Name = s.Name, Color = s.Color }).ToListAsync(cancellationToken);
			var dto = new WeatherAlertRefsDto
			{
				Kinds = kinds,
				Levels = levels.Select(l =>
				{
					var stateId = MapIconWeatherCatalog.StateId(l.Id);
					var known = iconStateKeys.TryGetValue(stateId, out var stateKey);
					return new WeatherAlertLevelRefDto
					{
						Id = l.Id, Name = l.Name, Color = LevelColours.GetValueOrDefault(l.Id, UnknownLevelColour),
						MapIconStateId = known ? stateId : null, MapIconStateKey = known ? stateKey : null,
					};
				}).ToList(),
				Severities = severities,
			};
			var version = HashOf(JsonSerializer.Serialize(dto));
			return version == knownVersion
				? new(WeatherAlertQueryOutcome.NotModified, Version: version)
				: new(WeatherAlertQueryOutcome.Done, dto, version);
		}

		public async Task<WeatherAlertQueryResult<WeatherAlertGeoJson>> GetAreasAsync(int userId, int companyId, bool includeMarine, string? knownVersion, CancellationToken cancellationToken)
		{
			var denied = await CheckAsync<WeatherAlertGeoJson>(userId, companyId, cancellationToken);
			if (denied != null) return denied;

			// The version first, from the light columns only: a client that holds it gets 304 and no geometry is read. "Active" is the one rule (end time still ahead), evaluated now on every request and
			// the version is made from the active set, so an alert that expires leaves the shapes (and the ETag changes) without any feeder write. Nothing is cached on the server.
			var now = time.GetUtcNow().UtcDateTime;
			var active = WeatherAlertActivity.Active(now, includeMarine);
			var heads = await repository.GetQueryable<WeatherAlert>(active).Where(a => a.AreaSimplified != null)
				.AsNoTracking().OrderBy(a => a.Id).Select(a => new { a.Id, a.AreaVersion }).ToListAsync(cancellationToken);
			var version = HashOf(string.Join(',', heads.Select(h => $"{h.Id}.{h.AreaVersion}")));
			if (version == knownVersion) return new(WeatherAlertQueryOutcome.NotModified, Version: version);

			var rows = await repository.GetQueryable<WeatherAlert>(active).Where(a => a.AreaSimplified != null)
				.AsNoTracking().OrderBy(a => a.Id).Select(a => new { a.Id, a.AreaVersion, a.AreaSimplified }).ToListAsync(cancellationToken);
			using var stream = new MemoryStream();
			using (var writer = new Utf8JsonWriter(stream))
			{
				writer.WriteStartObject();
				writer.WriteString("type", "FeatureCollection");
				writer.WriteStartArray("features");
				foreach (var row in rows)
				{
					writer.WriteStartObject();
					writer.WriteString("type", "Feature");
					writer.WriteNumber("id", row.Id);
					writer.WriteStartObject("properties");
					writer.WriteNumber("id", row.Id);
					writer.WriteNumber("areaVersion", row.AreaVersion);
					writer.WriteEndObject();
					writer.WritePropertyName("geometry");
					WriteGeometry(writer, row.AreaSimplified!, 4);   // 4 decimals = 11 m: the simplified shape is for drawing
					writer.WriteEndObject();
				}
				writer.WriteEndArray();
				writer.WriteEndObject();
			}
			// The version is the one computed from the heads; a feed update between the two reads only makes the next request a cache miss.
			return new(WeatherAlertQueryOutcome.Done, new WeatherAlertGeoJson(stream.ToArray(), false), version);
		}

		public async Task<WeatherAlertQueryResult<WeatherAlertGeoJson>> GetAreaAsync(int userId, int companyId, int alertId, int? version, CancellationToken cancellationToken)
		{
			var denied = await CheckAsync<WeatherAlertGeoJson>(userId, companyId, cancellationToken);
			if (denied != null) return denied;
			var row = await repository.GetQueryable<WeatherAlert>(a => a.Id == alertId && a.Area != null).AsNoTracking()
				.Select(a => new { a.Id, a.AreaVersion, a.Area }).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return new(WeatherAlertQueryOutcome.NotFound);

			Geometry geometry = row.Area!;
			if (geometry.NumPoints > LargeAreaVertices)
			{
				geometry = TopologyPreservingSimplifier.Simplify(geometry, LargeAreaTolerance);
			}
			using var stream = new MemoryStream();
			using (var writer = new Utf8JsonWriter(stream))
			{
				writer.WriteStartObject();
				writer.WriteString("type", "Feature");
				writer.WriteNumber("id", row.Id);
				writer.WriteStartObject("properties");
				writer.WriteNumber("id", row.Id);
				writer.WriteNumber("areaVersion", row.AreaVersion);
				writer.WriteEndObject();
				writer.WritePropertyName("geometry");
				WriteGeometry(writer, geometry, 5);
				writer.WriteEndObject();
			}
			// Immutable only for the exact version the client asked for: without or with another ?v= the body is the current one but must be revalidated.
			return new(WeatherAlertQueryOutcome.Done, new WeatherAlertGeoJson(stream.ToArray(), version == row.AreaVersion), row.AreaVersion.ToString());
		}

		public async Task<WeatherAlertQueryResult<WeatherAlertDetailsDto>> GetDetailsAsync(int userId, int companyId, int alertId, CancellationToken cancellationToken)
		{
			var denied = await CheckAsync<WeatherAlertDetailsDto>(userId, companyId, cancellationToken);
			if (denied != null) return denied;
			var alert = await repository.GetQueryable<WeatherAlert>(a => a.Id == alertId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (alert == null) return new(WeatherAlertQueryOutcome.NotFound);
			// An alert that is over is history: still readable for 24 hours (the vehicles that left it), then not found. Over means not active by the one rule: ended by the feeder, or its end time passed
			// (the feeder's sweep may be a minute behind), or it has no end time at all (then the last message time stands in for the end).
			var now = time.GetUtcNow().UtcDateTime;
			if (!WeatherAlertActivity.IsActive(alert, now))
			{
				var over = alert.EndedDate ?? alert.EndDate ?? alert.ExpirationDate ?? alert.LastSentDate;
				if (over < now - RecentLeaverWindow) return new(WeatherAlertQueryOutcome.NotFound);
			}

			var provider = await repository.GetQueryable<WeatherAlertProvider>(p => p.Id == alert.ProviderId).AsNoTracking().Select(p => p.Name).FirstOrDefaultAsync(cancellationToken);
			var urgency = await repository.GetQueryable<WeatherAlertUrgency>(u => u.Id == alert.UrgencyId).AsNoTracking().Select(u => u.Name).FirstOrDefaultAsync(cancellationToken);
			var certainty = await repository.GetQueryable<WeatherAlertCertainty>(c => c.Id == alert.CertaintyId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);

			// The caller's vehicles: the same device set and privacy rules as the map, so a hidden vehicle never shows here either.
			var memberIds = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(repository, companyId, cancellationToken);
			var deviceSet = await CompanyMapDeviceSetReader.ReadAsync(repository, companyId, memberIds, cancellationToken);
			var visible = deviceSet.ActiveDeviceIds.Where(id => !deviceSet.HiddenDeviceIds.Contains(id)).ToList();
			var since = now - RecentLeaverWindow;
			var stays = await repository.GetQueryable<WeatherAlertDevice>(d => d.WeatherAlertId == alertId && d.CompanyId == companyId && (d.LeftDate == null || d.LeftDate > since))
				.AsNoTracking().OrderBy(d => d.EnteredDate).Select(d => new WeatherAlertDetailsDeviceDto
				{
					Id = d.Id, GpsDeviceId = d.GpsDeviceId, EnteredDate = d.EnteredDate, LeftDate = d.LeftDate,
					ProximityId = d.ProximityId, InsideEnteredDate = d.InsideEnteredDate, DistanceM = d.DistanceM, IsApproaching = d.IsApproaching,
				})
				.ToListAsync(cancellationToken);

			return new(WeatherAlertQueryOutcome.Done, new WeatherAlertDetailsDto
			{
				Id = alert.Id,
				ProviderId = alert.ProviderId,
				Sender = provider ?? string.Empty,
				EventKindId = alert.EventKindId,
				LevelId = alert.LevelId,
				SeverityId = alert.SeverityId,
				UrgencyId = alert.UrgencyId,
				CertaintyId = alert.CertaintyId,
				Urgency = urgency,
				Certainty = certainty,
				IsMarine = alert.IsMarine,
				Headline = alert.Headline,
				Description = alert.Description,
				Instructions = alert.Instructions,
				HeadlineFr = alert.HeadlineFr,
				DescriptionFr = alert.DescriptionFr,
				InstructionsFr = alert.InstructionsFr,
				AreaDescription = alert.AreaDescription,
				EffectiveDate = alert.EffectiveDate,
				OnsetDate = alert.OnsetDate,
				StartDate = alert.OnsetDate ?? alert.EffectiveDate ?? alert.FirstSentDate,
				EndDate = alert.EndDate,
				ExpirationDate = alert.ExpirationDate,
				EndedDate = alert.EndedDate,
				AreaVersion = alert.AreaVersion,
				Devices = stays.Where(s => visible.Contains(s.GpsDeviceId)).ToList(),
			});
		}

		private async Task<WeatherAlertQueryResult<T>?> CheckAsync<T>(int userId, int companyId, CancellationToken cancellationToken)
		{
			var access = await CompanyMapDeviceSetReader.CheckAccessAsync(repository, userId, companyId, cancellationToken);
			return access switch
			{
				CompanyMapAccess.Allowed => null,
				CompanyMapAccess.Forbidden => new(WeatherAlertQueryOutcome.Forbidden),
				_ => new(WeatherAlertQueryOutcome.CompanyUnavailable),
			};
		}

		private static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..20].ToLowerInvariant();

		/// <summary>GeoJSON MultiPolygon ([lon, lat]) with the coordinates rounded to <paramref name="decimals"/> places.</summary>
		internal static void WriteGeometry(Utf8JsonWriter writer, Geometry geometry, int decimals)
		{
			void Ring(LineString ring)
			{
				writer.WriteStartArray();
				foreach (var c in ring.Coordinates)
				{
					writer.WriteStartArray();
					writer.WriteNumberValue(Math.Round(c.X, decimals));
					writer.WriteNumberValue(Math.Round(c.Y, decimals));
					writer.WriteEndArray();
				}
				writer.WriteEndArray();
			}
			void PolygonCoordinates(Polygon polygon)
			{
				writer.WriteStartArray();
				Ring(polygon.ExteriorRing);
				foreach (var hole in polygon.InteriorRings) Ring(hole);
				writer.WriteEndArray();
			}
			// Always a MultiPolygon, so the client handles one shape (the simplifier may hand back a single Polygon).
			writer.WriteStartObject();
			writer.WriteString("type", "MultiPolygon");
			writer.WritePropertyName("coordinates");
			writer.WriteStartArray();
			for (var i = 0; i < geometry.NumGeometries; i++)
			{
				if (geometry.GetGeometryN(i) is Polygon p) PolygonCoordinates(p);
			}
			writer.WriteEndArray();
			writer.WriteEndObject();
		}
	}
}
