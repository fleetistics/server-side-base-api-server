using System.Text.Json;

namespace api_server.MapIcons
{
	/// <summary>One entry of the icon change log: who did what, to which icon or assignment, and when.</summary>
	public class MapIconChangeLogEntryDto
	{
		public long Id { get; set; }
		public DateTime CreationDate { get; set; }
		public int? UserId { get; set; }
		/// <summary>The user's display name now (a user who was deleted since has none).</summary>
		public string? UserName { get; set; }
		/// <summary>Null for a library or platform change; the company for a company's own assignment change.</summary>
		public int? CompanyId { get; set; }
		public string? CompanyName { get; set; }
		public short ActionId { get; set; }
		/// <summary>The action's name from the catalog, readable as it stands, for example <c>File replaced</c> or <c>Assignment set</c>; <see cref="ActionId"/> is the stable key.</summary>
		public string Action { get; set; } = default!;
		public int? IconId { get; set; }
		public string? IconCode { get; set; }
		public string? IconName { get; set; }
		public string? ColorKey { get; set; }
		/// <summary>Null after a reset, because the row is gone; the slot is then in <see cref="Details"/>.</summary>
		public int? AssignmentId { get; set; }
		/// <summary>What the action recorded (old and new values, the slot, counts of an import), as it was written. Null when there is none.</summary>
		public JsonElement? Details { get; set; }
	}

	/// <summary>A page of the change log, newest first. <see cref="Total"/> counts all entries the caller may see under the same filter.</summary>
	public class MapIconChangeLogPageDto
	{
		public int Total { get; set; }
		public List<MapIconChangeLogEntryDto> Items { get; set; } = [];
	}
}
