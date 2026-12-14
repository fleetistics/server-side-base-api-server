using Microsoft.AspNetCore.Http;

namespace api_server.MapIcons
{
	/// <summary>
	/// The response headers of the icon files under <c>/media/map-icons/</c> (companyMapIcons_spec.md section 7.2). The map reads every icon into a
	/// canvas, which a browser allows only for an image whose server says the page's origin may (<c>Access-Control-Allow-Origin</c>); the
	/// <c>/media</c> static files are served before the CORS policy runs, so they never got it. The file names are content hashes, so a file never changes
	/// and may be cached for good; the files are SVG text the portal only ever draws, so nothing may run from them.
	/// </summary>
	public static class MapIconMediaHeaders
	{
		/// <summary>The URL path every icon file lives under (the media folder's own <c>/media</c> and the icon subfolder).</summary>
		public static readonly PathString IconsPath = new("/media/" + MapIconFileKey.UrlFolder);

		/// <summary>
		/// Sets the headers on a response for a file under <see cref="IconsPath"/>; any other path is left alone. The origin is echoed back only when it is
		/// one of <paramref name="allowedOrigins"/> (as written in <c>Cors:AllowedOrigins</c>, without a trailing slash), compared exactly, never a pattern.
		/// </summary>
		public static void Apply(HttpContext context, IReadOnlyCollection<string> allowedOrigins)
		{
			if (!context.Request.Path.StartsWithSegments(IconsPath))
			{
				return;
			}
			var headers = context.Response.Headers;
			headers.CacheControl = "public, max-age=31536000, immutable";
			headers.XContentTypeOptions = "nosniff";
			headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
			// The answer depends on who asks, so a shared cache must not hand one origin's answer to another.
			headers.Append("Vary", "Origin");
			var origin = context.Request.Headers.Origin.ToString();
			if (origin.Length > 0 && allowedOrigins.Contains(origin, StringComparer.Ordinal))
			{
				headers.AccessControlAllowOrigin = origin;
			}
		}
	}
}
