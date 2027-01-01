using api_server.Controllers.Roles.Dto;
using db_model.AppStructure;
using db_model.Permissions;
using exs.Database.Commons.Interfaces;

namespace api_server.Controllers.Roles.Services
{
	/// <summary>
	/// Stored access rights. They are in two tables: the rights on a page (<see cref="PermissionRole2ApplicationPage"/>) apply to every menu
	/// item that opens it, and only an item without a page has rights of its own (<see cref="Role2MenuItem"/>). Role2MenuItem rows of an
	/// item with a page are left over from before the page table and are never used.
	/// </summary>
	public sealed record RoleRights(IReadOnlyList<Role2MenuItem> Items, IReadOnlyList<PermissionRole2ApplicationPage> Pages)
	{
		public IReadOnlyList<int> RoleIds => Items.Select(r => r.PermissionRoleId).Concat(Pages.Select(r => r.PermissionRoleId)).Distinct().Order().ToList();

		public RoleRights ForRole(int roleId) => new(Items.Where(r => r.PermissionRoleId == roleId).ToList(), Pages.Where(r => r.PermissionRoleId == roleId).ToList());

		/// <summary>The rows of one scope only: a company's own, or the defaults with null.</summary>
		public RoleRights OfCompany(int? companyId) => new(Items.Where(r => r.CompanyId == companyId).ToList(), Pages.Where(r => r.CompanyId == companyId).ToList());

		/// <summary>True when the company has rows of its own in either table, i.e. it overrides the defaults or the role is its own.</summary>
		public bool HasCompanyRows(int companyId) => Items.Any(r => r.CompanyId == companyId) || Pages.Any(r => r.CompanyId == companyId);

		/// <summary>
		/// The flags per page for flags given per menu item. Items that open the same page share its rights, so a flag set on any of them is set.
		/// Items without a page, and items that are not in the menu, are left out.
		/// </summary>
		public static List<(int PageId, RoleMenuItemGrantDto Grant)> PageGrants(IReadOnlyCollection<ApplicationMenuItem> items, IEnumerable<RoleMenuItemGrantDto> grants)
		{
			var pageOf = items.Where(i => i.ApplicationPageId != null).ToDictionary(i => i.Id, i => i.ApplicationPageId!.Value);
			return grants
				.Where(g => pageOf.ContainsKey(g.ApplicationMenuItemId))
				.GroupBy(g => pageOf[g.ApplicationMenuItemId])
				.Select(g => (g.Key, new RoleMenuItemGrantDto
				{
					ApplicationMenuItemId = g.First().ApplicationMenuItemId,
					CanView = g.Any(x => x.CanView),
					CanCreate = g.Any(x => x.CanCreate),
					CanEdit = g.Any(x => x.CanEdit),
					CanDelete = g.Any(x => x.CanDelete),
				}))
				.ToList();
		}

		/// <summary>Adds new rows for rights given per menu item, each to the table it belongs to. The caller makes sure none of them exists yet.</summary>
		public static void CreateRows(IRepository repository, int roleId, int? companyId, IReadOnlyCollection<ApplicationMenuItem> items, IEnumerable<Role2MenuItem> rights)
		{
			var grants = rights.Select(r => new RoleMenuItemGrantDto
			{
				ApplicationMenuItemId = r.ApplicationMenuItemId,
				CanView = r.CanView == true,
				CanCreate = r.CanCreate == true,
				CanEdit = r.CanEdit == true,
				CanDelete = r.CanDelete == true,
			}).ToList();

			var withoutPage = items.Where(i => i.ApplicationPageId == null).Select(i => i.Id).ToHashSet();
			foreach (var grant in grants.Where(g => withoutPage.Contains(g.ApplicationMenuItemId))) repository.Create(ItemRow(roleId, companyId, grant));
			foreach (var (pageId, grant) in PageGrants(items, grants)) repository.Create(PageRow(roleId, companyId, pageId, grant));
		}

		public static Role2MenuItem ItemRow(int roleId, int? companyId, RoleMenuItemGrantDto grant) => new()
		{
			PermissionRoleId = roleId,
			CompanyId = companyId,
			ApplicationMenuItemId = grant.ApplicationMenuItemId,
			CanView = grant.CanView,
			CanCreate = grant.CanCreate,
			CanEdit = grant.CanEdit,
			CanDelete = grant.CanDelete,
		};

		public static PermissionRole2ApplicationPage PageRow(int roleId, int? companyId, int pageId, RoleMenuItemGrantDto grant) => new()
		{
			PermissionRoleId = roleId,
			CompanyId = companyId,
			ApplicationPageId = pageId,
			CanView = grant.CanView,
			CanCreate = grant.CanCreate,
			CanEdit = grant.CanEdit,
			CanDelete = grant.CanDelete,
		};
	}
}
