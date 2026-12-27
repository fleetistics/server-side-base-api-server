using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>What a file is, from its first bytes. The name and the sent type are never believed.</summary>
	public static class IncidentFileTypes
	{
		/// <summary>Enough for every check: the PDF mark may start anywhere in the first 1024 bytes.</summary>
		public const int HeadLength = 1032;

		public sealed record Detected(short Kind, string ContentType, string Extension);

		private static readonly HashSet<string> Mp4Brands =
			["isom", "iso2", "iso3", "iso4", "iso5", "iso6", "mp41", "mp42", "avc1", "M4V ", "M4VH", "M4VP", "MSNV", "dash", "mmp4", "f4v ", "XAVC"];

		/// <summary>Null for anything that is not JPG, PNG, WebP, PDF, MP4, MOV, 3GP or WebM.</summary>
		public static Detected? Detect(ReadOnlySpan<byte> head)
		{
			// A picture is stored as JPEG by the processor, whatever it was.
			var picture = new Detected(IncidentFileKind.Photo, "image/jpeg", ".jpg");
			if (head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return picture;
			if (head.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return picture;
			if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return picture;

			// ISO media. HEIC, AVIF and M4A start the same way, so only video brands pass.
			if (head.Length >= 12 && head[4..8].SequenceEqual("ftyp"u8))
			{
				var brand = System.Text.Encoding.Latin1.GetString(head[8..12]);
				if (brand == "qt  ") return new(IncidentFileKind.Video, "video/quicktime", ".mov");
				if (brand.StartsWith("3g", StringComparison.Ordinal)) return new(IncidentFileKind.Video, "video/3gpp", ".3gp");
				return Mp4Brands.Contains(brand) ? new(IncidentFileKind.Video, "video/mp4", ".mp4") : null;
			}
			// EBML with the WebM document type; Matroska is refused.
			if (head.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]))
			{
				return head[..Math.Min(head.Length, 64)].IndexOf("webm"u8) >= 0 ? new(IncidentFileKind.Video, "video/webm", ".webm") : null;
			}
			return head[..Math.Min(head.Length, 1024 + 4)].IndexOf("%PDF-"u8) >= 0 ? new(IncidentFileKind.Pdf, "application/pdf", ".pdf") : null;
		}
	}
}
