namespace api_server.Rideshare
{
	public sealed class RideshareKeyBoxDto
	{
		public int Id { get; set; }
		public string Serial { get; set; } = default!;
		public int? CompanyAssetId { get; set; }
		public string? AssetCode { get; set; }
		public string? AssetName { get; set; }
		public string Version { get; set; } = default!;
		public string? MovedBy { get; set; }
		public DateTime? MovedDate { get; set; }
		/// <summary>The reserved and checked out reservations of the box's asset; they lose the box when it leaves the asset.</summary>
		public List<string> OpenReservations { get; set; } = [];
	}

	public sealed class RideshareKeyBoxListDto
	{
		public string TimeZoneId { get; set; } = default!;
		public List<RideshareKeyBoxDto> Items { get; set; } = [];
	}

	public sealed class RideshareKeyBoxSaveDto
	{
		public string? Serial { get; set; }
		/// <summary>Empty keeps the stored code of an existing box.</summary>
		public string? Code { get; set; }
		/// <summary>Empty puts the box on no asset.</summary>
		public int? CompanyAssetId { get; set; }
		public string? Version { get; set; }
	}

	public sealed class RideshareKeyBoxCodeDto
	{
		public string Code { get; set; } = default!;
	}

	public sealed class RideshareBreakdownContactDto
	{
		public string Name { get; set; } = default!;
		public string WhenToCall { get; set; } = default!;
		public string Phone { get; set; } = default!;
	}

	public sealed class RideshareBreakdownDto
	{
		/// <summary>The caller may change key boxes and this help: Administrator, Fleet Manager, or Edit on Rideshare.</summary>
		public bool CanManage { get; set; }
		public string? WhatToDo { get; set; }
		public List<RideshareBreakdownContactDto> Contacts { get; set; } = [];
		/// <summary>Empty while nothing is saved.</summary>
		public string? Version { get; set; }
		public string? SavedBy { get; set; }
		public DateTime? SavedDate { get; set; }
		public string TimeZoneId { get; set; } = default!;
	}

	public sealed class RideshareBreakdownSaveDto
	{
		public string? WhatToDo { get; set; }
		/// <summary>In the order shown.</summary>
		public List<RideshareBreakdownContactDto>? Contacts { get; set; }
		public string? Version { get; set; }
	}
}
