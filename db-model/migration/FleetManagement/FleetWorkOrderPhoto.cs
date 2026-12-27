namespace db_model.FleetManagement
{
	/// <summary>A photo of an order. The company is reached through the order. The image is a file in the private photo folder.</summary>
	public class FleetWorkOrderPhoto
	{
		public int Id { get; set; }
		public int WorkOrderId { get; set; }
		/// <summary>Made by the server (a Guid plus .jpg); the only part of a path.</summary>
		public string FileName { get; set; } = default!;
		/// <summary>The client's file name, display text only.</summary>
		public string OriginalName { get; set; } = default!;
		public int Width { get; set; }
		public int Height { get; set; }
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
