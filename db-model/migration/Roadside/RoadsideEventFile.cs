namespace db_model.Roadside
{
	/// <summary>A photo, video or PDF of a roadside event. The file itself is in the private file store; none is removed.</summary>
	public class RoadsideEventFile
	{
		public int Id { get; set; }
		public int EventId { get; set; }
		/// <summary>As for incidents: 1 photo, 2 video, 3 PDF.</summary>
		public short KindId { get; set; }
		public string FileName { get; set; } = default!;
		public string OriginalName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
