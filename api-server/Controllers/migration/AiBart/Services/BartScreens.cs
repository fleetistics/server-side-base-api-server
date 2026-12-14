using api_server.Controllers.Menu.Dto;

namespace api_server.AiBart
{
	/// <summary>One menu entry the user can see. Menus are per company and per role, so a screen is known by its title path, not by a fixed id.</summary>
	/// <param name="Id">The menu item id, as text (what the model is told and may answer with).</param>
	/// <param name="Name">The item's title.</param>
	/// <param name="Breadcrumb">The menu path, for example "Admin › User Management".</param>
	/// <param name="Path">The portal route; null for a group that is not a page.</param>
	public sealed record BartScreen(string Id, string Name, string Breadcrumb, string? Path);

	public static class BartScreens
	{
		public const string Separator = " › ";

		/// <summary>The caller's menu tree as a flat list: only what the user may view (the tree is already limited by role, licences and the company's menu).</summary>
		public static IReadOnlyList<BartScreen> Flatten(IEnumerable<MenuItemDto> nodes) => flatten(nodes, []).ToList();

		/// <summary>The visible screen with this breadcrumb (case-insensitive), or null.</summary>
		public static BartScreen? Find(IReadOnlyList<BartScreen> screens, string? breadcrumb) =>
			string.IsNullOrWhiteSpace(breadcrumb) ? null : screens.FirstOrDefault(s => string.Equals(s.Breadcrumb, breadcrumb, StringComparison.OrdinalIgnoreCase));

		private static IEnumerable<BartScreen> flatten(IEnumerable<MenuItemDto> nodes, List<string> trail)
		{
			foreach (var node in nodes)
			{
				var path = new List<string>(trail) { node.Title };
				yield return new BartScreen(node.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), node.Title, string.Join(Separator, path), node.Path);
				foreach (var child in flatten(node.Children, path)) yield return child;
			}
		}
	}
}
