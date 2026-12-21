using Microsoft.EntityFrameworkCore;
using db_model.Companies;
using db_model.Gps;
using db_model.WeatherAlerts;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	/// <summary>
	/// Weather alerts (spec: new-gen-wa/WEATHER_ALERTS_HANDOFF.md). The feeder (exs.feeder-weather-alerts) is the only writer, apart from the
	/// OpenWeather inbox endpoint, which inserts into weather_alert_inbox. The tables live here and not in the feeders' model on purpose:
	/// the API reads them (and an administrator edits kinds and types), and the feeders' context stays free of spatial types.
	/// All geometry is WGS84 (SRID 4326, X = longitude, Y = latitude).
	/// </summary>
	public partial class MainDatabaseContext
	{
		private const string GeometryPolygons = "geometry (MultiPolygon, 4326)";

		private void createWeatherAlertsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<WeatherAlert>(entity =>
			{
				entity.ToTable("weather_alert");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FirstProviderMessageId).HasMaxLength(400);
				entity.Property(e => e.CurrentProviderMessageId).HasMaxLength(400);
				entity.Property(e => e.StatusId).HasDefaultValue(WeatherAlertStatus.Actual).HasSentinel(WeatherAlertStatus.Actual);
				entity.Property(e => e.IsMarine).HasDefaultValue(false);
				entity.Property(e => e.ProviderColour).HasMaxLength(32);
				// The limits of the old system (headline 255, description 4096, instructions 2048); the feeder truncates, it never fails on length.
				entity.Property(e => e.Headline).HasMaxLength(255);
				entity.Property(e => e.Description).HasMaxLength(4096);
				entity.Property(e => e.Instructions).HasMaxLength(2048);
				entity.Property(e => e.HeadlineFr).HasMaxLength(255);
				entity.Property(e => e.DescriptionFr).HasMaxLength(4096);
				entity.Property(e => e.InstructionsFr).HasMaxLength(2048);
				entity.Property(e => e.AreaDescription).HasMaxLength(2000);
				entity.Property(e => e.CreationDate).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
				entity.Property(e => e.Area).HasColumnType(GeometryPolygons);
				entity.Property(e => e.AreaSimplified).HasColumnType(GeometryPolygons);
				entity.Property(e => e.IconPoint).HasColumnType("geometry (Point, 4326)");
				entity.Property(e => e.AreaVersion).HasDefaultValue(0);
				// The map and the portal read by area, so the geometry columns have GiST indexes. (The matching does not use Area: it
				// uses weather_alert_area_part, see there.)
				entity.HasIndex(e => e.Area).HasMethod("gist");
				entity.HasIndex(e => e.IconPoint).HasMethod("gist");
				// The few thousand alerts that are active are what every job looks at (sweep, vanish check, matching); history is never scanned.
				entity.HasIndex(e => new { e.ProviderId, e.IsMarine }).HasFilter("\"EndedDate\" IS NULL").HasDatabaseName("IX_weather_alert_active");
				// Retention deletes ended alerts by age.
				entity.HasIndex(e => e.EndedDate);
				entity.HasIndex(e => e.EventTypeId);   // FK index
				entity.HasOne<WeatherAlertProvider>().WithMany().HasForeignKey(e => e.ProviderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertEventType>().WithMany().HasForeignKey(e => e.EventTypeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertEventKind>().WithMany().HasForeignKey(e => e.EventKindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertLevel>().WithMany().HasForeignKey(e => e.LevelId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertSeverity>().WithMany().HasForeignKey(e => e.SeverityId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertUrgency>().WithMany().HasForeignKey(e => e.UrgencyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertCertainty>().WithMany().HasForeignKey(e => e.CertaintyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertResponse>().WithMany().HasForeignKey(e => e.ResponseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertEndReason>().WithMany().HasForeignKey(e => e.EndReasonId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertAreaSource>().WithMany().HasForeignKey(e => e.AreaSourceId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<WeatherAlertMessage>(entity =>
			{
				entity.ToTable("weather_alert_message");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ProviderMessageId).HasMaxLength(400);
				entity.Property(e => e.References).HasMaxLength(8000);
				// Payload: the raw provider message (JSON or XML), unbounded on purpose.
				entity.Property(e => e.ReceivedDate).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
				// "Seen again" is decided here: a repeated message (restart, relay retry, two sources) hits the index, not a duplicate row.
				entity.HasIndex(e => new { e.ProviderId, e.ProviderMessageId }).IsUnique().HasDatabaseName("UX_weather_alert_message_provider_id");
				entity.HasIndex(e => e.WeatherAlertId);   // FK index: the chain's messages
				entity.HasIndex(e => e.ReceivedDate);     // retention by age
				// Cascade: a message means nothing without its chain, and chains are deleted only by retention (400 days, messages are kept 90).
				entity.HasOne<WeatherAlert>().WithMany().HasForeignKey(e => e.WeatherAlertId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<WeatherAlertProvider>().WithMany().HasForeignKey(e => e.ProviderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertMessageType>().WithMany().HasForeignKey(e => e.MessageTypeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<WeatherAlertAreaPart>(entity =>
			{
				entity.ToTable("weather_alert_area_part");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Part).HasColumnType("geometry (Geometry, 4326)");
				entity.HasIndex(e => e.WeatherAlertId);   // FK index; the rebuild deletes a chain's parts
				entity.HasIndex(e => e.Part).HasMethod("gist");
				entity.HasOne<WeatherAlert>().WithMany().HasForeignKey(e => e.WeatherAlertId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<WeatherAlertNearbyPart>(entity =>
			{
				entity.ToTable("weather_alert_nearby_part");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Part).HasColumnType("geometry (Geometry, 4326)");
				entity.HasIndex(e => e.WeatherAlertId);   // FK index; the rebuild deletes a chain's parts
				entity.HasIndex(e => e.Part).HasMethod("gist");
				entity.HasOne<WeatherAlert>().WithMany().HasForeignKey(e => e.WeatherAlertId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<WeatherAlertNearbyRule>(entity =>
			{
				entity.ToTable("weather_alert_nearby_rule");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// One rule per (kind, level); the level may be null ("any level"), which a plain unique index would allow twice, hence two partial indexes.
				entity.HasIndex(e => new { e.EventKindId, e.LevelId }).IsUnique().HasFilter("\"LevelId\" IS NOT NULL").HasDatabaseName("UX_weather_alert_nearby_rule_level");
				entity.HasIndex(e => e.EventKindId).IsUnique().HasFilter("\"LevelId\" IS NULL").HasDatabaseName("UX_weather_alert_nearby_rule_anylevel");
				entity.HasOne<WeatherAlertEventKind>().WithMany().HasForeignKey(e => e.EventKindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertLevel>().WithMany().HasForeignKey(e => e.LevelId).OnDelete(DeleteBehavior.Restrict);
				entity.HasData(WeatherAlertNearbyRuleSeed.Rows.Select(r => new WeatherAlertNearbyRule { Id = r.Id, EventKindId = r.EventKindId, LevelId = r.LevelId, DistanceM = r.DistanceM }));
			});

			modelBuilder.Entity<WeatherAlertZone>(entity =>
			{
				entity.ToTable("weather_alert_zone");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Code).HasMaxLength(20);
				entity.Property(e => e.Name).HasMaxLength(255);
				entity.Property(e => e.Area).HasColumnType(GeometryPolygons);
				entity.Property(e => e.AreaSimplified).HasColumnType(GeometryPolygons);
				// One shape per UGC code, whatever list it was found in.
				entity.HasIndex(e => e.Code).IsUnique().HasDatabaseName("UX_weather_alert_zone_code");
				entity.HasIndex(e => e.Area).HasMethod("gist");
				entity.HasOne<WeatherAlertZoneKind>().WithMany().HasForeignKey(e => e.KindId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<WeatherAlertDevice>(entity =>
			{
				entity.ToTable("weather_alert_device");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EnteredLocation).HasColumnType("geometry (Point, 4326)");
				entity.Property(e => e.ProximityId).HasDefaultValue(WeatherAlertProximity.Inside).HasSentinel(WeatherAlertProximity.Inside);
				entity.Property(e => e.IsApproaching).HasDefaultValue(false);
				// The rule the matching relies on: a vehicle has at most ONE open stay per alert. Filtered, because a vehicle that leaves and
				// comes back has several (closed) stays.
				entity.HasIndex(e => new { e.WeatherAlertId, e.GpsDeviceId }).IsUnique().HasFilter("\"LeftDate\" IS NULL").HasDatabaseName("UX_weather_alert_device_open");
				// "Who is inside now" of a company, for the portal page.
				entity.HasIndex(e => new { e.CompanyId, e.WeatherAlertId }).HasFilter("\"LeftDate\" IS NULL").HasDatabaseName("IX_weather_alert_device_company_open");
				entity.HasIndex(e => e.GpsDeviceId);   // FK index: a vehicle's alerts
				entity.HasIndex(e => e.LeftDate);      // retention by age
				// Cascade from the alert (owned by it, deleted only by retention); Restrict for devices and companies, which are soft-deleted.
				entity.HasOne<WeatherAlert>().WithMany().HasForeignKey(e => e.WeatherAlertId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<GpsDevice>().WithMany().HasForeignKey(e => e.GpsDeviceId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertDeviceLeftReason>().WithMany().HasForeignKey(e => e.LeftReasonId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertProximity>().WithMany().HasForeignKey(e => e.ProximityId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<WeatherAlertInbox>(entity =>
			{
				entity.ToTable("weather_alert_inbox");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ReceivedDate).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
				entity.Property(e => e.Error).HasMaxLength(500);
				// Body: the push as received, unbounded on purpose (the endpoint limits it to 256 KB).
				// Queue shape (db-structure 13.6): the index holds only what waits for the feeder.
				entity.HasIndex(e => e.Id).HasFilter("\"ProcessedDate\" IS NULL").HasDatabaseName("IX_weather_alert_inbox_pending");
				entity.HasIndex(e => e.ReceivedDate);   // retention by age
				entity.HasOne<WeatherAlertInboxSource>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<WeatherAlertEventKind>(entity =>
			{
				entity.ToTable("weather_alert_event_kind");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value; an administrator-added kind gets the next free number by hand
				entity.Property(e => e.Name).HasMaxLength(100);
				entity.Property(e => e.ToolTip).HasMaxLength(500);
				entity.Property(e => e.StatusId).HasDefaultValue(WeatherAlertEventKindStatus.Active).HasSentinel(WeatherAlertEventKindStatus.Active);
				entity.HasOne<WeatherAlertEventKindStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
				entity.HasData(
					kind(WeatherAlertEventKind.Tornado, "Tornado", "Tornado warnings and watches"),
					kind(WeatherAlertEventKind.SevereThunderstorm, "Severe Thunderstorm", "Severe thunderstorms: hail, damaging wind"),
					kind(WeatherAlertEventKind.Lightning, "Lightning", "Lightning"),
					kind(WeatherAlertEventKind.Rain, "Rain", "Heavy rain"),
					kind(WeatherAlertEventKind.Flood, "Flood", "Flash, river, coastal and lakeshore flooding"),
					kind(WeatherAlertEventKind.WinterStorm, "Winter Storm / Snow & Ice", "Snow, blizzard, ice storm, freezing rain, snow squall"),
					kind(WeatherAlertEventKind.Freeze, "Freeze / Frost", "Freeze and frost"),
					kind(WeatherAlertEventKind.Cold, "Cold", "Extreme cold"),
					kind(WeatherAlertEventKind.Heat, "Heat", "Extreme heat"),
					kind(WeatherAlertEventKind.Wind, "Wind", "High wind"),
					kind(WeatherAlertEventKind.Fog, "Fog", "Dense and freezing fog"),
					kind(WeatherAlertEventKind.Dust, "Dust", "Blowing dust, dust storms, ashfall"),
					kind(WeatherAlertEventKind.Smoke, "Smoke / Air Quality", "Smoke, air quality and air stagnation"),
					kind(WeatherAlertEventKind.Fire, "Fire", "Fire weather and fires"),
					kind(WeatherAlertEventKind.Hurricane, "Hurricane / Tropical", "Hurricanes, typhoons and tropical storms"),
					kind(WeatherAlertEventKind.StormSurge, "Storm Surge", "Storm surge"),
					kind(WeatherAlertEventKind.Tsunami, "Tsunami", "Tsunami"),
					kind(WeatherAlertEventKind.HighSurf, "High Surf / Rip Current", "High surf, rip currents, beach hazards"),
					kind(WeatherAlertEventKind.Marine, "Marine", "Marine products: gale, storm, small craft, hazardous seas"),
					kind(WeatherAlertEventKind.Avalanche, "Avalanche", "Avalanche"),
					kind(WeatherAlertEventKind.CivilEmergency, "Civil Emergency", "Civil emergencies, evacuations, missing children, hazardous materials"),
					kind(WeatherAlertEventKind.Test, "Test", "Test messages"),
					kind(WeatherAlertEventKind.General, "General", "Everything not mapped to a hazard yet"));
			});

			modelBuilder.Entity<WeatherAlertEventType>(entity =>
			{
				entity.ToTable("weather_alert_event_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(200);
				entity.Property(e => e.EventKindId).HasDefaultValue(WeatherAlertEventKind.General).HasSentinel(WeatherAlertEventKind.General);
				entity.Property(e => e.DefaultLevelId).HasDefaultValue(WeatherAlertLevel.Other).HasSentinel(WeatherAlertLevel.Other);
				// "Tornado Warning", "tornado warning " and "TORNADO WARNING" are one type: the name compares case-insensitively (the shared
				// collation, db-structure 9), so the unique index and a plain == both do it.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Name).UseCollation(CaseInsensitiveCollation);
				}
				entity.HasIndex(e => new { e.ProviderId, e.Name }).IsUnique().HasDatabaseName("UX_weather_alert_event_type_name");
				entity.HasIndex(e => e.EventKindId);   // FK index
				entity.HasOne<WeatherAlertProvider>().WithMany().HasForeignKey(e => e.ProviderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertEventKind>().WithMany().HasForeignKey(e => e.EventKindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<WeatherAlertLevel>().WithMany().HasForeignKey(e => e.DefaultLevelId).OnDelete(DeleteBehavior.Restrict);
				// Seeded with fixed ids. A HasData row with an explicit id does not move the identity sequence, so the migration moves it past the
				// seed by hand (see the migration): the feeder inserts new types with the next number.
				entity.HasData(WeatherAlertEventTypeSeed.Rows.Select(r => new WeatherAlertEventType
				{
					Id = r.Id, ProviderId = r.ProviderId, Name = r.Name, EventKindId = r.EventKindId, DefaultLevelId = r.DefaultLevelId,
				}));
			});

			modelBuilder.Entity<WeatherAlertFeedState>(entity =>
			{
				entity.ToTable("weather_alert_feed_state");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Job).HasMaxLength(40);
				entity.Property(e => e.LastError).HasMaxLength(1000);
				entity.HasIndex(e => e.Job).IsUnique().HasDatabaseName("UX_weather_alert_feed_state_job");
			});

			modelBuilder.Entity<WeatherAlertSeenFile>(entity =>
			{
				entity.ToTable("weather_alert_seen_file");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(300);
				entity.Property(e => e.SeenDate).ValueGeneratedOnAdd().HasDefaultValueSql("now()");
				entity.HasIndex(e => e.Name).IsUnique().HasDatabaseName("UX_weather_alert_seen_file_name");
				entity.HasIndex(e => e.SeenDate);   // the purge after 3 days
			});

			createWeatherAlertRefs(modelBuilder);
		}

		private static WeatherAlertEventKind kind(short id, string name, string toolTip) => new() { Id = id, Name = name, ToolTip = toolTip, MapIconKindId = db_model.MapIcons.MapIconWeatherCatalog.KindId(id) };

		private static void refTable<T>(ModelBuilder modelBuilder, string table, params T[] rows) where T : class
		{
			modelBuilder.Entity<T>(entity =>
			{
				entity.ToTable(table);
				entity.HasKey("Id");
				entity.Property("Id").ValueGeneratedNever();   // the Id is the constant's value
				entity.HasData(rows);
			});
		}

		private void createWeatherAlertRefs(ModelBuilder modelBuilder)
		{
			refTable(modelBuilder, "weather_alert_provider",
				new WeatherAlertProvider { Id = WeatherAlertProvider.Nws, Name = "NWS" },
				new WeatherAlertProvider { Id = WeatherAlertProvider.Fema, Name = "FEMA (IPAWS)" },
				new WeatherAlertProvider { Id = WeatherAlertProvider.OpenWeather, Name = "OpenWeather" },
				new WeatherAlertProvider { Id = WeatherAlertProvider.Eccc, Name = "ECCC" });
			refTable(modelBuilder, "weather_alert_category",
				new WeatherAlertCategory { Id = WeatherAlertCategory.Geo, Name = "Geo" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Met, Name = "Met" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Safety, Name = "Safety" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Security, Name = "Security" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Rescue, Name = "Rescue" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Fire, Name = "Fire" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Health, Name = "Health" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Env, Name = "Env" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Transport, Name = "Transport" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Infra, Name = "Infra" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Cbrne, Name = "CBRNE" },
				new WeatherAlertCategory { Id = WeatherAlertCategory.Other, Name = "Other" });
			refTable(modelBuilder, "weather_alert_certainty",
				new WeatherAlertCertainty { Id = WeatherAlertCertainty.Observed, Name = "Observed" },
				new WeatherAlertCertainty { Id = WeatherAlertCertainty.Likely, Name = "Likely" },
				new WeatherAlertCertainty { Id = WeatherAlertCertainty.Possible, Name = "Possible" },
				new WeatherAlertCertainty { Id = WeatherAlertCertainty.Unlikely, Name = "Unlikely" },
				new WeatherAlertCertainty { Id = WeatherAlertCertainty.Unknown, Name = "Unknown" });
			refTable(modelBuilder, "weather_alert_response",
				new WeatherAlertResponse { Id = WeatherAlertResponse.Shelter, Name = "Shelter" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.Evacuate, Name = "Evacuate" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.Prepare, Name = "Prepare" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.Execute, Name = "Execute" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.Avoid, Name = "Avoid" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.Monitor, Name = "Monitor" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.Assess, Name = "Assess" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.AllClear, Name = "AllClear" },
				new WeatherAlertResponse { Id = WeatherAlertResponse.None, Name = "None" });
			// The old system keeps the severity colours in its own database; these are first values for the later map work to change.
			refTable(modelBuilder, "weather_alert_severity",
				new WeatherAlertSeverity { Id = WeatherAlertSeverity.Extreme, Name = "Extreme", Color = "#D50000" },
				new WeatherAlertSeverity { Id = WeatherAlertSeverity.Severe, Name = "Severe", Color = "#FF6D00" },
				new WeatherAlertSeverity { Id = WeatherAlertSeverity.Moderate, Name = "Moderate", Color = "#FFC400" },
				new WeatherAlertSeverity { Id = WeatherAlertSeverity.Minor, Name = "Minor", Color = "#00B0FF" },
				new WeatherAlertSeverity { Id = WeatherAlertSeverity.Unknown, Name = "Unknown", Color = "#9E9E9E" });
			refTable(modelBuilder, "weather_alert_status",
				new WeatherAlertStatus { Id = WeatherAlertStatus.Actual, Name = "Actual" },
				new WeatherAlertStatus { Id = WeatherAlertStatus.Exercise, Name = "Exercise" },
				new WeatherAlertStatus { Id = WeatherAlertStatus.System, Name = "System" },
				new WeatherAlertStatus { Id = WeatherAlertStatus.Test, Name = "Test" },
				new WeatherAlertStatus { Id = WeatherAlertStatus.Draft, Name = "Draft" });
			refTable(modelBuilder, "weather_alert_message_type",
				new WeatherAlertMessageType { Id = WeatherAlertMessageType.Alert, Name = "Alert" },
				new WeatherAlertMessageType { Id = WeatherAlertMessageType.Update, Name = "Update" },
				new WeatherAlertMessageType { Id = WeatherAlertMessageType.Cancel, Name = "Cancel" },
				new WeatherAlertMessageType { Id = WeatherAlertMessageType.Ack, Name = "Ack" },
				new WeatherAlertMessageType { Id = WeatherAlertMessageType.Error, Name = "Error" });
			refTable(modelBuilder, "weather_alert_urgency",
				new WeatherAlertUrgency { Id = WeatherAlertUrgency.Immediate, Name = "Immediate" },
				new WeatherAlertUrgency { Id = WeatherAlertUrgency.Expected, Name = "Expected" },
				new WeatherAlertUrgency { Id = WeatherAlertUrgency.Future, Name = "Future" },
				new WeatherAlertUrgency { Id = WeatherAlertUrgency.Past, Name = "Past" },
				new WeatherAlertUrgency { Id = WeatherAlertUrgency.Unknown, Name = "Unknown" });
			refTable(modelBuilder, "weather_alert_level",
				new WeatherAlertLevel { Id = WeatherAlertLevel.Emergency, Name = "Emergency" },
				new WeatherAlertLevel { Id = WeatherAlertLevel.Warning, Name = "Warning" },
				new WeatherAlertLevel { Id = WeatherAlertLevel.Watch, Name = "Watch" },
				new WeatherAlertLevel { Id = WeatherAlertLevel.Advisory, Name = "Advisory" },
				new WeatherAlertLevel { Id = WeatherAlertLevel.Statement, Name = "Statement" },
				new WeatherAlertLevel { Id = WeatherAlertLevel.Other, Name = "Other" });
			refTable(modelBuilder, "weather_alert_end_reason",
				new WeatherAlertEndReason { Id = WeatherAlertEndReason.Expired, Name = "Expired" },
				new WeatherAlertEndReason { Id = WeatherAlertEndReason.Cancelled, Name = "Cancelled" },
				new WeatherAlertEndReason { Id = WeatherAlertEndReason.Vanished, Name = "Vanished" },
				new WeatherAlertEndReason { Id = WeatherAlertEndReason.Ended, Name = "Ended" },
				new WeatherAlertEndReason { Id = WeatherAlertEndReason.Replaced, Name = "Replaced" });
			refTable(modelBuilder, "weather_alert_device_left_reason",
				new WeatherAlertDeviceLeftReason { Id = WeatherAlertDeviceLeftReason.DroveOut, Name = "DroveOut" },
				new WeatherAlertDeviceLeftReason { Id = WeatherAlertDeviceLeftReason.AlertEnded, Name = "AlertEnded" },
				new WeatherAlertDeviceLeftReason { Id = WeatherAlertDeviceLeftReason.AreaChanged, Name = "AreaChanged" },
				new WeatherAlertDeviceLeftReason { Id = WeatherAlertDeviceLeftReason.Hidden, Name = "Hidden" });
			refTable(modelBuilder, "weather_alert_proximity",
				new WeatherAlertProximity { Id = WeatherAlertProximity.Inside, Name = "Inside" },
				new WeatherAlertProximity { Id = WeatherAlertProximity.Nearby, Name = "Nearby" });
			refTable(modelBuilder, "weather_alert_zone_kind",
				new WeatherAlertZoneKind { Id = WeatherAlertZoneKind.County, Name = "county" },
				new WeatherAlertZoneKind { Id = WeatherAlertZoneKind.Forecast, Name = "forecast" },
				new WeatherAlertZoneKind { Id = WeatherAlertZoneKind.Fire, Name = "fire" },
				new WeatherAlertZoneKind { Id = WeatherAlertZoneKind.Marine, Name = "marine" });
			refTable(modelBuilder, "weather_alert_area_source",
				new WeatherAlertAreaSource { Id = WeatherAlertAreaSource.Polygons, Name = "Polygons" },
				new WeatherAlertAreaSource { Id = WeatherAlertAreaSource.Zones, Name = "Zones" });
			refTable(modelBuilder, "weather_alert_inbox_source",
				new WeatherAlertInboxSource { Id = WeatherAlertInboxSource.Relay, Name = "Relay" },
				new WeatherAlertInboxSource { Id = WeatherAlertInboxSource.Direct, Name = "Direct" });
			refTable(modelBuilder, "weather_alert_event_kind_status",
				new WeatherAlertEventKindStatus { Id = WeatherAlertEventKindStatus.Active, Name = "Active" },
				new WeatherAlertEventKindStatus { Id = WeatherAlertEventKindStatus.Archived, Name = "Archived" });
		}
	}
}
