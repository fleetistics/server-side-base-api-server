using System.Diagnostics.CodeAnalysis;
using db_model.Media;

namespace api_server.Medias
{
	public class UploadedMediaDto
	{
		// For JSON: with only the mapping constructor, System.Text.Json would use it and ignore 'required' in the OpenAPI schema.
		public UploadedMediaDto() { }

		[SetsRequiredMembers]
		public UploadedMediaDto(UploadedMedia media)
		{
            Id = media.Id;
            Url = media.FileName;
			PreviewUrl = media.PreviewFileName;
			MediaType = media.MediaType;
		}

        public required int Id { get; set; }
        public required string Url { get; set; }
        public short? GroupKey { get; set; }
        public string? PreviewUrl { get; set; }
		public byte MediaType { get; set; } //MediaType
	}
}
