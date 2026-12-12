namespace api_server.OrgStructure
{
	/// <summary>One unit on the path from the root to the caller's main unit (GET /api/org/me, root first).</summary>
	public class OrgPathItemDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>1 Corporate, 2 Division, 3 Region, 4 Branch.</summary>
		public short LevelId { get; set; }
	}
}
