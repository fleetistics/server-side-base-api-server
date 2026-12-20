namespace api_server.CustomerDocumentation
{
	/// <summary>The customer-visible pages with their guidance, and whether the caller may edit it.</summary>
	public class CustomerDocumentationDto
	{
		/// <summary>True when the caller's company is a SiteOwner (CC staff).</summary>
		public bool CanEdit { get; set; }

		public List<CustomerPageDocDto> Pages { get; set; } = [];
	}
}
