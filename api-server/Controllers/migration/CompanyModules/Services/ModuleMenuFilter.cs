using api_server.Controllers.Menu.Dto;

namespace api_server.CompanyModules
{
	/// <summary>Takes the items of the switched-off modules out of a menu. No database access.</summary>
	public static class ModuleMenuFilter
	{
		/// <summary>At and below this address nothing is looked at.</summary>
		private const string Admin = "/admin";

		/// <summary>
		/// Without the items at the addresses of <paramref name="offModules"/>. Such an item with something left below it stays as a heading without a page;
		/// a group without a page goes when all below it was taken out. Everything else stays as it was.
		/// </summary>
		public static List<MenuItemDto> Without(IEnumerable<MenuItemDto> menu, IEnumerable<PortalModule> offModules)
		{
			var off = offModules.SelectMany(m => m.Addresses).Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
			return Filter(menu, off);
		}

		private static string Normalize(string path) => path.TrimEnd('/');

		private static List<MenuItemDto> Filter(IEnumerable<MenuItemDto> items, HashSet<string> off)
		{
			var kept = new List<MenuItemDto>();
			foreach (var item in items)
			{
				var path = item.Path == null ? null : Normalize(item.Path);
				if (string.Equals(path, Admin, StringComparison.OrdinalIgnoreCase))
				{
					kept.Add(item);
					continue;
				}
				var children = Filter(item.Children, off);
				var isOff = path != null && off.Contains(path);
				if (children.Count == 0 && (isOff || (path == null && item.Children.Count > 0))) continue;
				kept.Add(new MenuItemDto
				{
					Id = item.Id, Title = item.Title, Description = item.Description, Icon = item.Icon, Path = isOff ? null : item.Path,
					DividerBefore = item.DividerBefore, DividerAfter = item.DividerAfter, CanEdit = item.CanEdit, CanCreate = item.CanCreate, CanDelete = item.CanDelete,
					Children = children,
				});
			}
			return kept;
		}
	}
}
