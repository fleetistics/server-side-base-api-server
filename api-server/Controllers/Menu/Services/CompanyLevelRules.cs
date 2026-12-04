using db_model.AppStructure;
using db_model.Companies.refs;

namespace api_server.Controllers.Menu.Services
{
	/// <summary>
	/// The company permission level of pages (ApplicationPage.CompanyPermissionLevelId). Levels run from most to least privileged
	/// (1 site owner, 2 dealer, 3 account), and a page marked with a level is the lowest level that may use it: a page marked 2 is for
	/// dealers and site owners, a page marked 1 for site owners only, a page without a level for everybody. No database access.
	/// </summary>
	public static class CompanyLevelRules
	{
		/// <summary>A company without a level is an ordinary account.</summary>
		public const short DefaultLevel = CompanyPermissionLevel.Account;

		public static short LevelOf(short? companyLevel) => companyLevel ?? DefaultLevel;

		public static bool IsAllowed(short? pageLevel, short? companyLevel) => pageLevel == null || pageLevel >= LevelOf(companyLevel);

		public static bool IsValidLevel(short level) => level is >= CompanyPermissionLevel.SiteOwner and <= CompanyPermissionLevel.Account;

		/// <summary>
		/// The items a company of this level may not have: those whose page is not allowed, with everything below them. Items without
		/// a page (groups, links) are not excluded by themselves.
		/// </summary>
		public static HashSet<int> ExcludedItemIds(IReadOnlyCollection<ApplicationMenuItem> items, IReadOnlyDictionary<int, ApplicationPage> pages, short? companyLevel)
		{
			var byId = items.ToDictionary(i => i.Id);
			var directly = items
				.Where(i => i.ApplicationPageId is int pageId && pages.TryGetValue(pageId, out var page) && !IsAllowed(page.CompanyPermissionLevelId, companyLevel))
				.Select(i => i.Id)
				.ToHashSet();
			if (directly.Count == 0) return directly;

			var excluded = new HashSet<int>();
			foreach (var item in items)
			{
				// Walk up: excluded when this item or any ancestor is excluded. The seen set also ends a malformed cycle.
				var seen = new HashSet<int>();
				for (var current = item; ; )
				{
					if (directly.Contains(current.Id)) { excluded.Add(item.Id); break; }
					if (current.ParentId is not int parentId || !byId.TryGetValue(parentId, out var parent) || !seen.Add(current.Id)) break;
					current = parent;
				}
			}
			return excluded;
		}
	}
}
