using api_server.Medias;

namespace api_server.MapIcons
{
	/// <summary>
	/// The URL of an icon file, by the same rule as every other media file: <c>Media:BaseUrl</c> plus the path (<see cref="MediaUrlResolver"/>).
	/// The path is <c>map-icons/{key}</c> and holds the content hash, so a replaced file has a new URL and can be cached for good.
	/// </summary>
	public sealed class MapIconFileUrls
	{
		private readonly MediaUrlResolver mMediaUrls;

		public MapIconFileUrls(MediaUrlResolver mediaUrls)
		{
			mMediaUrls = mediaUrls;
		}

		/// <summary>The absolute URL of the file, or null when <paramref name="fileKey"/> is null or not a valid key (nothing outside the icon folder is ever named).</summary>
		public string? Absolute(string? fileKey) =>
			MapIconFileKey.IsValid(fileKey) ? mMediaUrls.ApplyAbsoluteUrl(MapIconFileKey.UrlFolder + "/" + fileKey) : null;
	}
}
