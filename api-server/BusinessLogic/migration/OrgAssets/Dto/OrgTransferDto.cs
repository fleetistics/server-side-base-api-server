namespace api_server.OrgAssets
{
	/// <summary>One transfer or loan of the company. Names are read live from the referenced rows; the company is always the caller's.</summary>
	public class OrgTransferDto
	{
		public int Id { get; set; }
		/// <summary>1 Transfer, 2 Loan (<see cref="db_model.OrgStructure.OrgTransferKind"/>).</summary>
		public short KindId { get; set; }
		/// <summary>Set for an asset (and then <see cref="UserId"/> is absent).</summary>
		public int? AssetId { get; set; }
		/// <summary>The asset's ID (code), the item label of an asset.</summary>
		public string? AssetCode { get; set; }
		/// <summary>Set for a user.</summary>
		public int? UserId { get; set; }
		/// <summary>The user's display name, the item label of a user.</summary>
		public string? UserDisplayName { get; set; }
		/// <summary>Absent for an asset that had no branch.</summary>
		public int? FromOrgUnitId { get; set; }
		public string? FromOrgUnitName { get; set; }
		public int ToOrgUnitId { get; set; }
		public string ToOrgUnitName { get; set; } = default!;
		/// <summary>The return-by date of a loan, yyyy-MM-dd; absent for a transfer.</summary>
		public DateOnly? Until { get; set; }
		public string? Reason { get; set; }
		public DateTime CreationDate { get; set; }
		public int CreatedByUserId { get; set; }
		public string CreatedByName { get; set; } = default!;
		/// <summary>Present once the loan was returned.</summary>
		public DateTime? ReturnedDate { get; set; }
		public int? ReturnedByUserId { get; set; }
		public string? ReturnedByName { get; set; }
		/// <summary>An active loan whose return-by date is before today in the company's time zone. Computed on read; nothing is written.</summary>
		public bool IsOverdue { get; set; }
	}
}
