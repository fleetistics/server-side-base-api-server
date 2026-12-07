namespace db_model.Media
{
	public class UploadedMedia
	{
		public int Id { get; set; }
        public string? OriginalFileName { get; set; }
        public required string FileName { get; set; }
        public string? PreviewFileName { get; set; }
		public byte MediaType { get; set; } //MediaType
        public required string Guid { get; set; }
        public DateTime LatestUpdate { get; set; }
	}
}
