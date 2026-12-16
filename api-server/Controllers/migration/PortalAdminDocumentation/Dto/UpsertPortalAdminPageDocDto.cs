using System.ComponentModel.DataAnnotations;
using db_model.PortalAdminDocumentation;

namespace api_server.PortalAdminDocumentation
{
	/// <summary>Creates or replaces the guidance of one page. Items are trimmed and empty ones dropped by the service, which then checks the item length and the counts.</summary>
	public class UpsertPortalAdminPageDocDto
	{
		[MaxLength(PortalAdminDocumentationLimits.OverviewMax)]
		public string? Overview { get; set; }

		[MaxLength(PortalAdminDocumentationLimits.CapabilitiesMax)]
		public string[] Capabilities { get; set; } = [];

		[MaxLength(PortalAdminDocumentationLimits.StepsMax)]
		public string[] Steps { get; set; } = [];

		/// <summary>Null: today's UTC date.</summary>
		public DateOnly? ReviewedAt { get; set; }

		/// <summary>The <c>Version</c> last read. Required to replace existing guidance; ignored when the page has none yet.</summary>
		[MaxLength(PortalAdminDocumentationLimits.VersionMax)]
		public string? Version { get; set; }
	}
}
