using System.ComponentModel.DataAnnotations;
using db_model.CustomerDocumentation;
using db_model.PortalAdminDocumentation;

namespace api_server.CustomerDocumentation
{
	/// <summary>Creates or replaces the guidance of one customer page. Items are trimmed and empty ones dropped by the service, which then checks the item length and the counts.</summary>
	public class UpsertCustomerPageDocDto
	{
		[MaxLength(CustomerDocumentationLimits.OverviewMax)]
		public string? Overview { get; set; }

		[MaxLength(CustomerDocumentationLimits.StepsMax)]
		public string[] Steps { get; set; } = [];

		[MaxLength(CustomerDocumentationLimits.TipsMax)]
		public string? Tips { get; set; }

		/// <summary>Null: today's UTC date.</summary>
		public DateOnly? ReviewedAt { get; set; }

		/// <summary>The <c>Version</c> last read. Required to replace existing guidance; ignored when the page has none yet.</summary>
		[MaxLength(PortalAdminDocumentationLimits.VersionMax)]
		public string? Version { get; set; }
	}
}
