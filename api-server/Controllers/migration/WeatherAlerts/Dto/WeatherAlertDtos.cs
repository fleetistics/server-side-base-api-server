namespace api_server.WeatherAlerts
{
	/// <summary>
	/// One active weather alert as the company map draws it (companyMapWeather_v2_plan.md S4): light, the same for every company. The description and instructions are not here;
	/// they load on demand (GET /api/weather-alerts/{id}), and the shape of the area is a separate request (GET /api/weather-alerts/areas and /{id}/area).
	/// </summary>
	public class WeatherAlertMapDto
	{
		public int Id { get; set; }
		/// <summary>1 NWS (US), 2 ECCC (Canada), ... (<c>WeatherAlertProvider</c>).</summary>
		public short ProviderId { get; set; }
		/// <summary>The hazard (tornado, flood, ...): the icon of the alert. Names in GET /api/weather-alerts/refs.</summary>
		public short EventKindId { get; set; }
		/// <summary>Emergency, warning, watch, advisory, statement, other: the colour of the alert.</summary>
		public short LevelId { get; set; }
		public short SeverityId { get; set; }
		/// <summary>True for a marine alert; the portal switches these on and off (the request flag <c>IncludeMarine</c> leaves them out of the answer).</summary>
		public bool IsMarine { get; set; }
		public string? Headline { get; set; }
		public string? AreaDescription { get; set; }
		public DateTime? EffectiveDate { get; set; }
		public DateTime? OnsetDate { get; set; }
		public DateTime? EndDate { get; set; }
		public DateTime? ExpirationDate { get; set; }
		/// <summary>A point inside the area, where the icon goes; null for an alert without an area.</summary>
		public double? IconLat { get; set; }
		public double? IconLon { get; set; }
		/// <summary>The bounding box of the area (for "fit the map to this alert"); null for an alert without an area.</summary>
		public double? BboxMinLon { get; set; }
		public double? BboxMinLat { get; set; }
		public double? BboxMaxLon { get; set; }
		public double? BboxMaxLat { get; set; }
		/// <summary>Changes whenever the shape changes: fetch GET /api/weather-alerts/{id}/area?v= again only when it moved.</summary>
		public int AreaVersion { get; set; }
		/// <summary>False for an alert without a usable shape (it is listed but never drawn and never matches a vehicle).</summary>
		public bool HasArea { get; set; }
		/// <summary>
		/// When the hazard starts: <c>coalesce(OnsetDate, EffectiveDate, FirstSentDate)</c>. The feeder keeps forecast alerts that start up to 2 days ahead, active from the day they are created, and matches
		/// vehicles against them early, so an alert can be listed (with stays) before it begins. There is deliberately no "upcoming" flag: it would go stale in rows the delta does not send again.
		/// The portal compares this with its own clock and treats a start more than 5 minutes ahead as upcoming.
		/// </summary>
		public DateTime? StartDate { get; set; }
	}

	/// <summary>
	/// One open stay of one of the company's vehicles in reach of an alert that is still active: <b>inside</b> its area or, for an alert with a nearby zone, <b>nearby</b> (outside the area but inside the zone),
	/// see <see cref="ProximityId"/>. Inside and nearby are the same row: a vehicle driving in keeps its <see cref="Id"/> and the row comes again in a later delta with the new values. Hidden (private) vehicles never appear.
	/// </summary>
	public class WeatherAlertDeviceMapDto
	{
		public long Id { get; set; }
		public int WeatherAlertId { get; set; }
		public int GpsDeviceId { get; set; }
		/// <summary>When the vehicle was first found in reach (inside or nearby).</summary>
		public DateTime EnteredDate { get; set; }
		/// <summary>1 inside the area, 2 nearby (<c>WeatherAlertProximity</c>). A client that only wants "inside" filters on 1; the portal shows nearby vehicles as "N km away".</summary>
		public short ProximityId { get; set; }
		/// <summary>When the vehicle was first found inside the area; null while it has only been nearby.</summary>
		public DateTime? InsideEnteredDate { get; set; }
		/// <summary>While nearby: metres from the vehicle to the area (about 1 km accurate); null while inside.</summary>
		public int? DistanceM { get; set; }
		/// <summary>While nearby: the vehicle is getting closer (the feeder's trend). False while inside.</summary>
		public bool IsApproaching { get; set; }
	}
}

namespace api_server.WeatherAlerts
{
	/// <summary>GET /api/weather-alerts/refs: names, icons and colours for the ids in <see cref="WeatherAlertMapDto"/>. Static: cached with an ETag.</summary>
	public class WeatherAlertRefsDto
	{
		public required List<WeatherAlertKindRefDto> Kinds { get; set; }
		public required List<WeatherAlertLevelRefDto> Levels { get; set; }
		public required List<WeatherAlertSeverityRefDto> Severities { get; set; }
	}

	public class WeatherAlertKindRefDto
	{
		public short Id { get; set; }
		public required string Name { get; set; }
		public string? ToolTip { get; set; }
		/// <summary>The map icon kind of this hazard, when one is assigned (the icon library work); null otherwise.</summary>
		public short? MapIconKindId { get; set; }
		/// <summary>The key of that map icon kind (<c>tornado</c>), the name the portal's icon resolver looks the kind up by; omitted when there is no map icon kind.</summary>
		public string? MapIconKindKey { get; set; }
	}

	public class WeatherAlertLevelRefDto
	{
		public short Id { get; set; }
		public required string Name { get; set; }
		/// <summary>Hex colour (#RRGGBB) of the level: the colour the alert is drawn in. Fixed in the server code; the level table has no colour column.</summary>
		public required string Color { get; set; }
		/// <summary>The map icon state of this level (the weather category's state, <c>200 + Id</c>); omitted when the state is not in the catalog yet.</summary>
		public short? MapIconStateId { get; set; }
		/// <summary>The key of that map icon state (<c>warning</c>), the name the portal's icon resolver looks the state up by.</summary>
		public string? MapIconStateKey { get; set; }
	}

	public class WeatherAlertSeverityRefDto
	{
		public short Id { get; set; }
		public required string Name { get; set; }
		public string? Color { get; set; }
	}

	/// <summary>GET /api/weather-alerts/{id}: the text and the facts the map list does not carry, and the caller's vehicles in the alert.</summary>
	public class WeatherAlertDetailsDto
	{
		public int Id { get; set; }
		public short ProviderId { get; set; }
		/// <summary>Who issued it. The alert tables keep no sender name, so this is the provider's name (NWS, ECCC, ...).</summary>
		public required string Sender { get; set; }
		public short EventKindId { get; set; }
		public short LevelId { get; set; }
		public short SeverityId { get; set; }
		public short UrgencyId { get; set; }
		public short CertaintyId { get; set; }
		public string? Urgency { get; set; }
		public string? Certainty { get; set; }
		public bool IsMarine { get; set; }
		public string? Headline { get; set; }
		public string? Description { get; set; }
		public string? Instructions { get; set; }
		public string? HeadlineFr { get; set; }
		public string? DescriptionFr { get; set; }
		public string? InstructionsFr { get; set; }
		public string? AreaDescription { get; set; }
		public DateTime? EffectiveDate { get; set; }
		public DateTime? OnsetDate { get; set; }
		/// <summary>When the hazard starts: <c>coalesce(OnsetDate, EffectiveDate, FirstSentDate)</c>; see <see cref="WeatherAlertMapDto.StartDate"/>.</summary>
		public DateTime? StartDate { get; set; }
		public DateTime? EndDate { get; set; }
		public DateTime? ExpirationDate { get; set; }
		/// <summary>Set when the alert has ended (it is still readable for a while, for the vehicles that left in the last 24 hours).</summary>
		public DateTime? EndedDate { get; set; }
		public int AreaVersion { get; set; }
		/// <summary>The caller's visible vehicles in reach of the alert now (inside, or nearby: see <see cref="WeatherAlertDetailsDeviceDto.ProximityId"/>), and those that left it in the last 24 hours. Hidden vehicles never appear.</summary>
		public required List<WeatherAlertDetailsDeviceDto> Devices { get; set; }
	}

	public class WeatherAlertDetailsDeviceDto
	{
		public long Id { get; set; }
		public int GpsDeviceId { get; set; }
		/// <summary>When the vehicle was first found in reach (inside or nearby).</summary>
		public DateTime EnteredDate { get; set; }
		/// <summary>Null while the vehicle is still in reach.</summary>
		public DateTime? LeftDate { get; set; }
		/// <summary>1 inside the area, 2 nearby (<c>WeatherAlertProximity</c>) at the newest run; for a stay that has left, how it was at the end.</summary>
		public short ProximityId { get; set; }
		/// <summary>When the vehicle was first found inside the area; null if it was only ever nearby.</summary>
		public DateTime? InsideEnteredDate { get; set; }
		/// <summary>While nearby: metres from the vehicle to the area (about 1 km accurate); null while inside.</summary>
		public int? DistanceM { get; set; }
		/// <summary>While nearby: the vehicle is getting closer. False while inside.</summary>
		public bool IsApproaching { get; set; }
	}

	/// <summary>
	/// GET /api/weather-alerts/status: is the feeder alive, so the portal can say "alerts may be out of date" instead of showing an empty list as "no alerts". No company data in it; the same answer for everyone, cached about 30 s.
	/// </summary>
	public class WeatherAlertStatusDto
	{
		/// <summary>When the feeder's lifecycle job (the one that ends expired alerts, every 60 s) last finished without error; null when it never did.</summary>
		public DateTime? LifecycleLastSuccess { get; set; }
		/// <summary>The newest OpenWeather push that reached the inbox; null when the inbox is empty.</summary>
		public DateTime? OpenWeatherInboxNewest { get; set; }
		/// <summary>True when there is at least one stale reason.</summary>
		public bool Stale { get; set; }
		/// <summary>"LifecycleStale" (no success within <c>WeatherAlerts:FeederStaleSeconds</c>, default 180, or never) and/or "OpenWeatherInboxStale" (nothing newer than <c>WeatherAlerts:OpenWeatherStaleMinutes</c>, default 30, or an empty inbox).</summary>
		public required List<string> StaleReasons { get; set; }
	}
}
