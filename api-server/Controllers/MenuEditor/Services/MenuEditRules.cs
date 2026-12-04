using api_server.Controllers.MenuEditor.Dto;

namespace api_server.Controllers.MenuEditor.Services
{
	/// <summary>What a menu being saved must look like. No database access.</summary>
	public static class MenuEditRules
	{
		public const int MaxItems = 1000;
		public const int MaxDepth = 6;
		public const int MaxTitleLength = 100;
		public const int MaxDescriptionLength = 300;
		public const int MaxIconLength = 60;
		public const int MaxPathLength = 300;

		/// <summary>
		/// Null when the items form a valid menu, otherwise what is wrong. Ids must be unique, positive ids must be in <paramref name="existingIds"/>
		/// and new items negative, parents must be in the list (and not form a cycle or go deeper than <see cref="MaxDepth"/>),
		/// texts must fit, pages must be in <paramref name="pageIds"/>.
		/// </summary>
		public static string? Validate(IReadOnlyList<MenuEditItemDto> items, IReadOnlySet<int> existingIds, IReadOnlySet<int> pageIds)
		{
			if (items.Count > MaxItems) return $"A menu has at most {MaxItems} items.";
			var byId = new Dictionary<int, MenuEditItemDto>();
			foreach (var item in items)
			{
				if (item.Id == 0) return "An item has no id; a new item takes a negative one.";
				if (!byId.TryAdd(item.Id, item)) return "Two items have the same id.";
				if (item.Id > 0 && !existingIds.Contains(item.Id)) return $"Item {item.Id} is not in this menu.";

				var title = item.Title?.Trim();
				if (string.IsNullOrEmpty(title)) return "Every item needs a title.";
				if (title.Length > MaxTitleLength) return $"A title has at most {MaxTitleLength} characters.";
				if (item.Description?.Length > MaxDescriptionLength) return $"A description has at most {MaxDescriptionLength} characters.";
				if (item.Icon?.Length > MaxIconLength) return $"An icon name has at most {MaxIconLength} characters.";
				if (item.Path?.Length > MaxPathLength) return $"A path has at most {MaxPathLength} characters.";
				if (item.PageId is int pageId && !pageIds.Contains(pageId)) return $"Item '{title}' names a page that does not exist.";
			}

			foreach (var item in items)
			{
				if (item.ParentId is not int parent) continue;
				if (!byId.ContainsKey(parent)) return $"Item '{item.Title}' is below an item that is not in the menu.";
				var level = 1;
				for (var current = item; current.ParentId is int up; level++)
				{
					if (level > MaxDepth) break;
					current = byId[up];
					if (current.ParentId is int next && !byId.ContainsKey(next)) return $"Item '{current.Title}' is below an item that is not in the menu.";
				}
				if (level > MaxDepth) return $"A menu goes at most {MaxDepth} levels deep, and an item cannot be below itself.";
			}
			return null;
		}

		/// <summary>New items ordered so that every item comes after its parent (the order they can be given real ids in).</summary>
		public static List<MenuEditItemDto> ParentsFirst(IReadOnlyList<MenuEditItemDto> items)
		{
			var byId = items.ToDictionary(i => i.Id);
			var result = new List<MenuEditItemDto>();
			var done = new HashSet<int>();
			void Visit(MenuEditItemDto item)
			{
				if (!done.Add(item.Id)) return;
				if (item.ParentId is int parent && byId.TryGetValue(parent, out var p)) Visit(p);
				result.Add(item);
			}
			foreach (var item in items) Visit(item);
			return result;
		}

		public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
	}
}
