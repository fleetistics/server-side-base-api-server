using System.Diagnostics.CodeAnalysis;
using db_model.Gps;
using db_model.Map;
using api_server.WeatherAlerts;
using db_model.UserManagement;

namespace api_server.CompanyMap
{
	/// <summary>Body of POST /api/company/map-context (see companyMapContext_spec.md). Both fields are omitted for a full reload.</summary>
	public class CompanyMapContextRequest
	{
		/// <summary>The DbLastUpdate of the previous answer (unix ms).</summary>
		public long? DbLastUpdate { get; set; }

		/// <summary>The MemberSetHash of the last answer that carried one. Opaque: sent back unchanged.</summary>
		public string? MemberSetHash { get; set; }

		/// <summary>
		/// The <c>IconConfigVersion</c> of the last answer, or the <c>ConfigVersion</c> of the last icon configuration the client fetched. Opaque:
		/// sent back unchanged. When it differs from the current one the answer says so, even if nothing else changed; when it is omitted
		/// (a client that does not draw configured icons) it never forces an answer.
		/// </summary>
		public string? IconConfigVersion { get; set; }

		/// <summary>
		/// False leaves the weather alert sections (<see cref="CompanyMapContextDelta.WeatherAlerts"/> and the three after it) out of the answer. Omitted means true. A change of this flag or of
		/// <see cref="IncludeMarine"/> takes effect for what changes next; to get the alerts of the new setting at once, ask for a full reload (omit <see cref="DbLastUpdate"/>).
		/// </summary>
		public bool? IncludeWeatherAlerts { get; set; }

		/// <summary>False leaves marine alerts out of the weather alert sections (the portal's switch). Omitted means true.</summary>
		public bool? IncludeMarine { get; set; }
	}

	/// <summary>A member of the company as the map needs them: no contact data and no government id image.</summary>
	public class MapUserDto
	{
		public MapUserDto() { }

		[SetsRequiredMembers]
		public MapUserDto(User user, string? avatarUrl)
		{
			Id = user.Id;
			DisplayName = user.DisplayName;
			AvatarUrl = avatarUrl;
			StatusId = user.StatusId;
			IconKeyOnMap = user.IconKeyOnMap;
		}

		public required int Id { get; set; }
		public required string DisplayName { get; set; }
		public string? AvatarUrl { get; set; }
		/// <summary>A row that is not Active removes the user from the map.</summary>
		public required short StatusId { get; set; }
		public short? IconKeyOnMap { get; set; }
	}

	/// <summary>A fleet device of the company, or the phone of one of its users.</summary>
	public class MapDeviceDto
	{
		public MapDeviceDto() { }

		[SetsRequiredMembers]
		public MapDeviceDto(GpsDevice device)
		{
			Id = device.Id;
			Name = device.Name;
			SerialNumber = device.SerialNumber;
			AssetTypeId = device.AssetTypeId;
			TypeId = device.TypeId;
			UserId = device.UserId;
			StatusId = device.StatusId;
		}

		public required int Id { get; set; }
		/// <summary>Optional: the client falls back to <see cref="SerialNumber"/> for the label.</summary>
		public string? Name { get; set; }
		public required string SerialNumber { get; set; }
		public int? AssetTypeId { get; set; }
		public int? TypeId { get; set; }
		/// <summary>Set for a phone: the user it belongs to.</summary>
		public int? UserId { get; set; }
		/// <summary>A row that is not Active removes the device from the map.</summary>
		public required short StatusId { get; set; }
	}

	/// <summary>Map state of one device with privacy applied: a hidden one has no coordinates.</summary>
	public class CompanyMapDeviceStateDto
	{
		public CompanyMapDeviceStateDto() { }

		[SetsRequiredMembers]
		public CompanyMapDeviceStateDto(GpsDeviceMapState state, bool isHidden)
		{
			GpsDeviceId = state.GpsDeviceId;
			StatusId = state.StatusId;
			IsHidden = isHidden;
			LatestUpdate = state.LatestUpdate;
			if (isHidden) return;
			Latitude = state.Location.Y;
			Longitude = state.Location.X;
			ActivityStatusId = state.ActivityStatusId;
			Speed = state.Speed;
			Dir = state.Dir;
			WarningFlags = state.WarningFlags == GpsDeviceWarning.None ? null : (short)state.WarningFlags;
		}

		public required int GpsDeviceId { get; set; }
		/// <summary>Null when <see cref="IsHidden"/>: a private position never leaves the server.</summary>
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public short? ActivityStatusId { get; set; }
		public float? Speed { get; set; }
		public short? Dir { get; set; }
		/// <summary>
		/// <see cref="GpsDeviceWarning"/> bits (1 low battery, 2 engine fault, 4 no recent position) for the alert badge. A state replaces the
		/// previous one as a whole, so a missing value means no warnings: it is omitted when there are none, and always for a hidden device,
		/// whose problems are as private as its position.
		/// </summary>
		public short? WarningFlags { get; set; }
		public required DateTime LatestUpdate { get; set; }
		/// <summary>A <see cref="GpsDeviceMapStatus"/> value.</summary>
		public required short StatusId { get; set; }
		/// <summary>True when location privacy hides the device: the client draws no marker.</summary>
		public required bool IsHidden { get; set; }
	}

	public class CompanyMapContextDelta
	{
		/// <summary>The cursor for the next request (unix ms).</summary>
		public required long DbLastUpdate { get; set; }
		/// <summary>True on a full reload: the client replaces all of its state.</summary>
		public bool? DoReloadAll { get; set; }
		public List<MapUserDto>? Users { get; set; }
		public List<MapDeviceDto>? Devices { get; set; }
		public List<CompanyMapDeviceStateDto>? DeviceMapStates { get; set; }
		/// <summary>Present only when the member set differs from the client's; always together with <see cref="MemberSetHash"/>.</summary>
		public List<int>? MemberIds { get; set; }
		public string? MemberSetHash { get; set; }
		/// <summary>The current icon configuration version of the caller's company (<c>{platform}.{company}</c>). When it differs from the one the client holds, the client fetches GET /api/company/map-icons/config.</summary>
		public string? IconConfigVersion { get; set; }

		/// <summary>
		/// The active weather alerts that are new or changed since the cursor (all active ones on a full reload), light rows, the same for every company. Same cursor protocol as the other
		/// sections; omitted when there are none. The shape comes from /api/weather-alerts/areas, the text from /api/weather-alerts/{id}.
		/// </summary>
		public List<WeatherAlertMapDto>? WeatherAlerts { get; set; }
		/// <summary>Alerts that ended or were cancelled since the cursor; the client also drops their vehicle stays.</summary>
		public List<int>? RemovedWeatherAlertIds { get; set; }
		/// <summary>The company's vehicles inside active alerts (open stays), new or changed since the cursor; hidden vehicles never appear.</summary>
		public List<WeatherAlertDeviceMapDto>? WeatherAlertDevices { get; set; }
		/// <summary>Stays that closed since the cursor, or that are no longer shown (the vehicle became private or inactive).</summary>
		public List<long>? RemovedWeatherAlertDeviceIds { get; set; }
	}
}
