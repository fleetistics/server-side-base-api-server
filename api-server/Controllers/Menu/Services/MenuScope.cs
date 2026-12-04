using db_model.AppStructure;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Menu.Services
{
	/// <summary>ApplicationMenuItem.StatusId. A null status counts as visible (the items loaded from nav-data have none).</summary>
	public static class MenuItemStatus
	{
		public const short Visible = 1;
		public const short Hidden = 13;

		public static bool IsHidden(short? statusId) => statusId == Hidden;
	}

	/// <summary>
	/// The menu a company works with: its own copy when it has one (it customised the standard menu), otherwise the standard menu
	/// (application_menu with OwnerCompanyId null). Access rights are stored per item; the default rights of the system roles point at
	/// items of the standard menu, so for a copy they are followed through <see cref="ApplicationMenuItem.SourceItemId"/>.
	/// </summary>
	public sealed class MenuScope
	{
		private MenuScope(ApplicationMenu menu, List<ApplicationMenuItem> items, IReadOnlyDictionary<int, ApplicationPage> pages, short? companyLevel, HashSet<int> excluded)
		{
			Menu = menu;
			Items = items;
			Pages = pages;
			CompanyLevel = companyLevel;
			Excluded = excluded;
		}

		public ApplicationMenu Menu { get; }

		/// <summary>Every item of the menu, including those the company level excludes.</summary>
		public List<ApplicationMenuItem> Items { get; }

		/// <summary>The pages the items open, by page id.</summary>
		public IReadOnlyDictionary<int, ApplicationPage> Pages { get; }

		/// <summary>The level of the company the scope was loaded for; null for the standard menu or a company without one.</summary>
		public short? CompanyLevel { get; }

		/// <summary>Items the company level excludes (their page needs a higher level) with everything below them. Always empty for the standard menu.</summary>
		public HashSet<int> Excluded { get; }

		/// <summary>The items the company may have: all except <see cref="Excluded"/>.</summary>
		public List<ApplicationMenuItem> VisibleItems => Excluded.Count == 0 ? Items : Items.Where(i => !Excluded.Contains(i.Id)).ToList();

		/// <summary>True when this is a company's own copy, false for the standard menu.</summary>
		public bool IsCopy => Menu.OwnerCompanyId != null;

		/// <summary>The ids of <see cref="VisibleItems"/>.</summary>
		public List<int> ItemIds => VisibleItems.Select(i => i.Id).OrderBy(i => i).ToList();

		/// <summary>The ids rights rows may point at in this scope: the visible items themselves and, for a copy, the standard items they were copied from.</summary>
		public List<int> RightsItemIds => VisibleItems.Select(i => i.Id).Concat(VisibleItems.Where(i => i.SourceItemId != null).Select(i => i.SourceItemId!.Value)).Distinct().ToList();

		/// <summary>
		/// The company menu when it has one of its own, otherwise the standard menu; null when there is no standard menu either. For a company,
		/// the items its permission level excludes are worked out too (<see cref="Excluded"/>).
		/// </summary>
		public static async Task<MenuScope?> LoadAsync(IRepository repository, int? companyId, CancellationToken cancellationToken)
		{
			ApplicationMenu? menu = null;
			if (companyId is int company)
			{
				menu = await repository.GetQueryable<ApplicationMenu>(m => m.OwnerCompanyId == company).AsNoTracking().OrderBy(m => m.Id).FirstOrDefaultAsync(cancellationToken);
			}
			menu ??= await LoadTemplateMenuAsync(repository, cancellationToken);
			if (menu == null) return null;

			var items = await repository.GetQueryable<ApplicationMenuItem>(i => i.MenuId == menu.Id).AsNoTracking().ToListAsync(cancellationToken);
			var pageIds = items.Where(i => i.ApplicationPageId != null).Select(i => i.ApplicationPageId!.Value).Distinct().ToList();
			var pages = await repository.GetQueryable<ApplicationPage>(p => pageIds.Contains(p.Id)).AsNoTracking().ToDictionaryAsync(p => p.Id, cancellationToken);

			short? level = null;
			var excluded = new HashSet<int>();
			if (companyId is int forCompany)
			{
				level = await repository.GetQueryable<Company>(c => c.Id == forCompany).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken);
				excluded = CompanyLevelRules.ExcludedItemIds(items, pages, level);
			}
			return new MenuScope(menu, items, pages, level, excluded);
		}

		public static Task<ApplicationMenu?> LoadTemplateMenuAsync(IRepository repository, CancellationToken cancellationToken) =>
			repository.GetQueryable<ApplicationMenu>(m => m.OwnerCompanyId == null).AsNoTracking().OrderBy(m => m.Id).FirstOrDefaultAsync(cancellationToken);

		/// <summary>
		/// The rows that apply to a role for a company (see RoleMenuPermissionRules.Effective), pointing at items of this menu: the company's
		/// own rows when it has any, otherwise the defaults, translated to the copy's items when this is a copy. Defaults for an item the
		/// copy no longer has are dropped.
		/// </summary>
		public List<Role2MenuItem> Effective(IEnumerable<Role2MenuItem> rows, int? companyId)
		{
			var list = rows.ToList();
			if (companyId is int company)
			{
				var own = list.Where(r => r.CompanyId == company).ToList();
				if (own.Count > 0) return Excluded.Count == 0 ? own : own.Where(r => !Excluded.Contains(r.ApplicationMenuItemId)).ToList();
			}
			var defaults = list.Where(r => r.CompanyId == null).ToList();
			var effective = IsCopy ? TranslateDefaults(defaults, Items) : defaults;
			return Excluded.Count == 0 ? effective : effective.Where(r => !Excluded.Contains(r.ApplicationMenuItemId)).ToList();
		}

		/// <summary>Default rows (which point at standard items) as rows on the copy's items; rows for items the copy does not have are left out.</summary>
		public static List<Role2MenuItem> TranslateDefaults(IEnumerable<Role2MenuItem> defaults, IEnumerable<ApplicationMenuItem> copyItems)
		{
			var bySource = new Dictionary<int, int>();
			foreach (var item in copyItems)
			{
				if (item.SourceItemId is int source) bySource.TryAdd(source, item.Id);
			}
			return defaults
				.Where(r => bySource.ContainsKey(r.ApplicationMenuItemId))
				.Select(r => new Role2MenuItem
				{
					Id = r.Id,
					PermissionRoleId = r.PermissionRoleId,
					CompanyId = r.CompanyId,
					ApplicationMenuItemId = bySource[r.ApplicationMenuItemId],
					CanView = r.CanView,
					CanCreate = r.CanCreate,
					CanEdit = r.CanEdit,
					CanDelete = r.CanDelete,
				})
				.ToList();
		}
	}
}
