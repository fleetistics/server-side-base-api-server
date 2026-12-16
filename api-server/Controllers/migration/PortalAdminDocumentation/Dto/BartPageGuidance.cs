namespace api_server.PortalAdminDocumentation
{
	/// <summary>
	/// What Ask Bart may use about one screen: the authored guidance and the documentation link. <c>DocRoute</c> is set only for Portal Admin screens and SiteOwner callers.
	/// </summary>
	public sealed record BartPageGuidance(string? Overview, IReadOnlyList<string> Steps, string? DocRoute);
}
