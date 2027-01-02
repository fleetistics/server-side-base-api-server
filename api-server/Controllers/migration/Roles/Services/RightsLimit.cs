using api_server.Controllers.Menu.Services;
using api_server.Controllers.Roles.Dto;
using db_model.AppStructure;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.RoleGuards
{
	/// <summary>Who saves a role's rights. The service reports back what it refused or left out.</summary>
	public sealed class RightsEditor(int userId, bool isSuperUser)
	{
		public int UserId { get; } = userId;

		/// <summary>Menu:SuperUserIds: every right, as in their menu.</summary>
		public bool IsSuperUser { get; } = isSuperUser;

		/// <summary>The menu names whose rights would go beyond the editor's own.</summary>
		public List<string> Refused { get; set; } = [];

		/// <summary>How many menus of a copied role lost a right because the editor does not have it.</summary>
		public int LeftOut { get; set; }
	}

	/// <summary>
	/// "You can never give more access than you have yourself": compares two sets of rights. Rights are compared per page for an item that opens one
	/// (items of one page share them) and per item otherwise, so the same comparison fits any two roles of a company.
	/// </summary>
	public static class RightsLimit
	{
		[Flags]
		public enum Rights { None = 0, View = 1, Create = 2, Edit = 4, Delete = 8 }

		public readonly record struct Target(bool IsPage, int Id);

		private static Target TargetOf(ApplicationMenuItem item) => item.ApplicationPageId is int page ? new Target(true, page) : new Target(false, item.Id);

		private static Rights Of(Role2MenuItem row) =>
			(row.CanView == true ? Rights.View : 0) | (row.CanCreate == true ? Rights.Create : 0) | (row.CanEdit == true ? Rights.Edit : 0) | (row.CanDelete == true ? Rights.Delete : 0);

		/// <summary>Rows per menu item (as MenuScope.Effective gives them) as rights per target.</summary>
		public static Dictionary<Target, Rights> ByTarget(IEnumerable<ApplicationMenuItem> items, IEnumerable<Role2MenuItem> rows)
		{
			var byId = items.ToDictionary(i => i.Id);
			var result = new Dictionary<Target, Rights>();
			foreach (var row in rows)
			{
				if (!byId.TryGetValue(row.ApplicationMenuItemId, out var item)) continue;
				var target = TargetOf(item);
				result[target] = result.GetValueOrDefault(target) | Of(row);
			}
			return result;
		}

		/// <summary>The targets where <paramref name="after"/> adds a right that <paramref name="limit"/> does not have. Taking away is never listed.</summary>
		public static List<Target> Beyond(IReadOnlyDictionary<Target, Rights> after, IReadOnlyDictionary<Target, Rights> before, IReadOnlyDictionary<Target, Rights> limit) =>
			after.Where(a => (a.Value & ~before.GetValueOrDefault(a.Key) & ~limit.GetValueOrDefault(a.Key)) != 0).Select(a => a.Key).ToList();

		public static List<string> Names(IEnumerable<ApplicationMenuItem> items, IReadOnlyCollection<Target> targets) =>
			items.Where(i => targets.Contains(TargetOf(i))).OrderBy(i => i.OrderBy ?? short.MaxValue).ThenBy(i => i.Id)
				.GroupBy(TargetOf).Select(g => g.First().Title).ToList();

		/// <summary>What the user's role gives in the company now, read from the database; nothing without a membership.</summary>
		public static async Task<Dictionary<Target, Rights>> OfUserAsync(IRepository repository, MenuScope scope, int companyId, int userId, CancellationToken cancellationToken)
		{
			var roleId = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == userId).AsNoTracking()
				.Select(m => (int?)m.PermissionRoleId).FirstOrDefaultAsync(cancellationToken);
			if (roleId is not int role) return [];
			var rights = await scope.LoadRightsAsync(repository, companyId, role, cancellationToken);
			return ByTarget(scope.VisibleItems, scope.Effective(rights, companyId));
		}

		/// <summary>A row of a copied role without the rights the editor lacks. True when something was left out.</summary>
		public static bool Mask(Role2MenuItem row, ApplicationMenuItem item, IReadOnlyDictionary<Target, Rights> limit)
		{
			var mine = limit.GetValueOrDefault(TargetOf(item));
			var lost = (Of(row) & ~mine) != 0;
			row.CanView = row.CanView == true && mine.HasFlag(Rights.View);
			row.CanCreate = row.CanCreate == true && mine.HasFlag(Rights.Create);
			row.CanEdit = row.CanEdit == true && mine.HasFlag(Rights.Edit);
			row.CanDelete = row.CanDelete == true && mine.HasFlag(Rights.Delete);
			return lost;
		}

		public static Target KeyOf(ApplicationMenuItem item) => TargetOf(item);

		public static RoleMenuItemGrantDto Grant(int itemId, Rights rights) => new()
		{
			ApplicationMenuItemId = itemId,
			CanView = rights.HasFlag(Rights.View),
			CanCreate = rights.HasFlag(Rights.Create),
			CanEdit = rights.HasFlag(Rights.Edit),
			CanDelete = rights.HasFlag(Rights.Delete),
		};
	}
}
