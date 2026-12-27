namespace api_server.Roadside
{
	public class RoadsideMemberDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public bool HasEmail { get; set; }
	}

	public class RoadsideProviderDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public string? Phone { get; set; }
		public bool IsActive { get; set; }
		public bool IsDefault { get; set; }
	}

	public class RoadsideSettingsDto
	{
		public bool NotifyOn { get; set; }
		public bool RemindOn { get; set; }
		public int RemindMinutes { get; set; }
		public bool CreateWorkOrder { get; set; }
		/// <summary>Only people who are members now.</summary>
		public List<int> NotifyUserIds { get; set; } = [];
		public List<int> RemindUserIds { get; set; } = [];
		public List<RoadsideMemberDto> Members { get; set; } = [];
		public List<RoadsideProviderDto> Providers { get; set; } = [];
		/// <summary>Empty while nothing was saved.</summary>
		public string Version { get; set; } = "";
		public DateTime? ChangedDate { get; set; }
		public string? ChangedByName { get; set; }
	}

	public class RoadsideSettingsSaveDto
	{
		public string? Version { get; set; }
		public bool NotifyOn { get; set; }
		public bool RemindOn { get; set; }
		public int? RemindMinutes { get; set; }
		public bool CreateWorkOrder { get; set; }
		public List<int>? NotifyUserIds { get; set; }
		public List<int>? RemindUserIds { get; set; }
	}

	public class RoadsideProviderSaveDto
	{
		public string? Name { get; set; }
		public string? Phone { get; set; }
		public bool IsActive { get; set; }
		public bool IsDefault { get; set; }
	}

	public class RoadsideProviderOptionDto
	{
		public string Name { get; set; } = default!;
		public string? Phone { get; set; }
		public bool IsDefault { get; set; }
	}

	public class RoadsideDispatchOptionsDto
	{
		public bool CreateWorkOrder { get; set; }
		/// <summary>The active providers.</summary>
		public List<RoadsideProviderOptionDto> Providers { get; set; } = [];
	}
}
