namespace api_server.LockedMenus
{
	/// <summary>An item of the company's menu that the caller's role does not open. No address: it cannot be followed.</summary>
	public class LockedMenuItemDto
	{
		public int Id { get; set; }
		public int? ParentId { get; set; }
		public string Title { get; set; } = default!;
		public string? Icon { get; set; }
		/// <summary>The place among its siblings; null sorts last.</summary>
		public short? Order { get; set; }
	}
}
