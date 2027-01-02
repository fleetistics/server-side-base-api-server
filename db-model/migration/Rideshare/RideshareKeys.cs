namespace db_model.Rideshare
{
	public static class RideshareKeyLimits
	{
		public const int Serial = 50;
		public const int CodeMin = 3;
		public const int Code = 12;
		public const int WhatToDo = 2000;
		public const int Contacts = 5;
		public const int ContactName = 100;
		public const int ContactWhen = 150;
		public const int Phone = 10;
	}

	/// <summary>A key box of a company, on one asset or on none. A removed box stays for its moves; its code is wiped.</summary>
	public class RideshareKeyBox
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public required string Serial { get; set; }
		/// <summary>The serial in upper case: the serial is unique per company without regard to case.</summary>
		public required string SerialKey { get; set; }
		/// <summary>Secret: answered only by its own endpoint, never logged, emailed or exported.</summary>
		public required string Code { get; set; }
		public int? CompanyAssetId { get; set; }
		public DateTime? RemovedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A box put on, moved between or taken off assets. The code is never part of it.</summary>
	public class RideshareKeyBoxMove
	{
		public long Id { get; set; }
		public int CompanyId { get; set; }
		public int KeyBoxId { get; set; }
		public int? FromAssetId { get; set; }
		public int? ToAssetId { get; set; }
		public int ByUserId { get; set; }
		public DateTime Date { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>What a driver does when a vehicle breaks down; one per company.</summary>
	public class RideshareBreakdownHelp
	{
		public int CompanyId { get; set; }
		public required string WhatToDo { get; set; }
		public int SavedByUserId { get; set; }
		public DateTime SavedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class RideshareBreakdownContact
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public short Position { get; set; }
		public required string Name { get; set; }
		public required string WhenToCall { get; set; }
		/// <summary>10 digits, or 911.</summary>
		public required string Phone { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
