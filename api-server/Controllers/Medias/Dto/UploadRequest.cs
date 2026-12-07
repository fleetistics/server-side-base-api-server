namespace api_server.Medias
{
	public class UploadRequest
	{
		public required IFormFile File { get; set; }
		public string? OriginalFileName { get; set; }
        public byte MediaType { get; set; }

		// Client-assigned identity for the logical media slot: re-uploading with the same
		// Guid replaces the file on the existing UploadedMedia row instead of creating a new one.
		public required string Guid { get; set; }
	}
}
