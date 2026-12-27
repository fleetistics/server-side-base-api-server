using db_model.Assets;

namespace db_model.FleetManagement
{
	/// <summary>The last expense number of a company.</summary>
	public class FleetExpenseCounter
	{
		public int CompanyId { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>An asset an expense is tagged to, with its part of the total.</summary>
	public class FleetExpenseAsset
	{
		public int ExpenseId { get; set; }
		public int CompanyAssetId { get; set; }
		public decimal Share { get; set; }
		public DateTime LatestUpdate { get; set; }

		public CompanyAsset? CompanyAsset { get; set; }
	}

	/// <summary>The creation of an expense and every change of its status, total or assets.</summary>
	public class FleetExpenseChange
	{
		public int Id { get; set; }
		public int ExpenseId { get; set; }
		/// <summary><see cref="ExpenseChangeKind"/>.</summary>
		public short KindId { get; set; }
		public short? FromStatusId { get; set; }
		public short? ToStatusId { get; set; }
		public decimal? FromTotal { get; set; }
		public decimal? ToTotal { get; set; }
		public int[] AddedAssetIds { get; set; } = [];
		public int[] RemovedAssetIds { get; set; } = [];
		/// <summary>Why it was rejected.</summary>
		public string? Reason { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A receipt. The file itself is in the private file folder shared with the incidents.</summary>
	public class FleetExpenseFile
	{
		public int Id { get; set; }
		public int ExpenseId { get; set; }
		/// <summary>1 picture, 3 PDF, as <see cref="IncidentFileKind"/>.</summary>
		public short KindId { get; set; }
		/// <summary>Made by the server.</summary>
		public string FileName { get; set; } = default!;
		public string OriginalName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
