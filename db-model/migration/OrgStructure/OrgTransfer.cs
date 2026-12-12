namespace db_model.OrgStructure
{
	/// <summary>
	/// History row of a transfer (an asset's branch changed, or a user's main unit moved) or a loan (an asset lent to another branch until a date). Never deleted:
	/// every FK is Restrict, so a unit named here can never be deleted, only deactivated (step 5 Q1), and users and companies are soft-deleted. Names are not stored;
	/// they are read from the referenced rows. Every writer takes the company's org advisory lock (OrgWriteLock).
	/// </summary>
	public class OrgTransfer
	{
		public int Id { get; set; }

		/// <summary>Every query filters by it.</summary>
		public int CompanyId { get; set; }

		/// <summary><see cref="OrgTransferKind"/>.</summary>
		public short KindId { get; set; }

		/// <summary>Exactly one of AssetId and UserId is set (check constraint).</summary>
		public int? AssetId { get; set; }

		/// <summary>A row of a user is always a Transfer.</summary>
		public int? UserId { get; set; }

		/// <summary>
		/// Where the item came from, read by the service at write time: an asset's branch (its home branch for a loan), or the user's main unit. Null only for a transfer
		/// of an asset that had no branch.
		/// </summary>
		public int? FromOrgUnitId { get; set; }

		/// <summary>A Branch of the company (checked by the service at write time).</summary>
		public int ToOrgUnitId { get; set; }

		/// <summary>The return-by date in the company's time zone. A loan has one and a transfer has none (check constraints).</summary>
		public DateOnly? Until { get; set; }

		/// <summary>Trimmed; null when empty.</summary>
		public string? Reason { get; set; }

		/// <summary>The caller.</summary>
		public int CreatedByUserId { get; set; }

		/// <summary>UTC, set once by the service.</summary>
		public DateTime CreationDate { get; set; }

		/// <summary>UTC. Set when the loan is returned (loan only). A loan with no ReturnedDate is "active".</summary>
		public DateTime? ReturnedDate { get; set; }

		/// <summary>Set together with <see cref="ReturnedDate"/>.</summary>
		public int? ReturnedByUserId { get; set; }

		public DateTime LatestUpdate { get; set; }
	}
}
