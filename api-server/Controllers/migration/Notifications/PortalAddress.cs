using api_server.Controllers.Join;
using db_model.Notifications;
using Microsoft.Extensions.Options;

namespace api_server.Notifications
{
	/// <summary>The configured address of the portal, or the caller's origin when the API's own CORS list allows it (as in the roadside settings).</summary>
	internal static class PortalAddress
	{
		public static string? Of(HttpContext context)
		{
			var url = context.RequestServices.GetRequiredService<IOptions<JoinOptions>>().Value.PortalBaseUrl;
			if (string.IsNullOrWhiteSpace(url))
			{
				var origin = context.Request.Headers.Origin.FirstOrDefault()?.TrimEnd('/');
				var allowed = context.RequestServices.GetRequiredService<IConfiguration>().GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
				url = origin != null && allowed.Any(o => o.Trim().TrimEnd('/') == origin) ? origin : null;
			}
			url = url?.Trim().TrimEnd('/');
			return url is { Length: > 0 and <= NotificationLimits.Url } && Uri.TryCreate(url, UriKind.Absolute, out var uri)
				&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? url : null;
		}
	}
}
