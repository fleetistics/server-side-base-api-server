namespace api_server.Medias
{
	public class InboundUploadedMediaDto
	{
        public required string Url { get; set; }
        public required string Guid { get; set; }
        public short? GroupKey { get; set; }
		public byte MediaType { get; set; } //MediaType
	}
}
