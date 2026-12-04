using api_server.Controllers.Menu.Dto;
using api_server.Controllers.MenuEditor.Services;
using api_server.Controllers.Roles.Services;
using db_model.AppStructure;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Menu.Services
{
	public interface IMenuService
	{
		/// <summary>
		/// The menu the user sees in the company they are working in: what their role there may view, as a tree. Empty when the
		/// user has no current company, no role in it, or the role may view nothing.
		/// </summary>
		Task<IReadOnlyList<MenuItemDto>> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken);

		/// <summary>
		/// The routes of items in the company's menu (hidden items left out) that the user may not use: the portal does not open those
		/// pages for them. A route the user can reach through another item is not in the list, and a page in no menu item is never restricted.
		/// </summary>
		Task<IReadOnlyList<string>> GetMyRestrictedPathsAsync(int userId, int? companyId, CancellationToken cancellationToken);
	}

	public sealed class MenuService : IMenuService
	{
		/// <summary>Configuration key: the ids of the users who see the whole menu of whatever company they work in (Menu:SuperUserIds, an array of user ids).</summary>
		public const string SuperUserIdsKey = "Menu:SuperUserIds";

		public MenuService(IRepository repository, IConfiguration configuration)
		{
			mRepository = repository;
			mSuperUserIds = configuration.GetSection(SuperUserIdsKey).Get<int[]>() ?? [];
		}

		public async Task<IReadOnlyList<MenuItemDto>> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken) =>
			(await LoadAsync(userId, companyId, cancellationToken)).Tree;

		public async Task<IReadOnlyList<string>> GetMyRestrictedPathsAsync(int userId, int? companyId, CancellationToken cancellationToken)
		{
			var (tree, scope, isSuperUser) = await LoadAsync(userId, companyId, cancellationToken);
			if (scope == null || isSuperUser) return [];

			var allowed = new HashSet<string>(StringComparer.Ordinal);
			void Collect(IEnumerable<MenuItemDto> nodes)
			{
				foreach (var node in nodes)
				{
					if (node.Path != null) allowed.Add(node.Path);
					Collect(node.Children);
				}
			}
			Collect(tree);

			var routes = MenuTreeBuilder.RoutesOf(scope.VisibleItems, scope.Pages).Where(p => !allowed.Contains(p)).ToList();

			// Pages the company level excludes are closed whether or not a menu item points at them.
			var level = CompanyLevelRules.LevelOf(scope.CompanyLevel);
			var tooHigh = await mRepository.GetQueryable<ApplicationPage>(p => p.ClientApplicationId == MenuEditorService.PortalClientApplicationId && p.CompanyPermissionLevelId != null && p.CompanyPermissionLevelId < level)
				.AsNoTracking().Select(p => p.Path).ToListAsync(cancellationToken);
			routes.AddRange(tooHigh.Select(MenuTreeBuilder.PageUrl));

			return routes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
		}

		private async Task<(IReadOnlyList<MenuItemDto> Tree, MenuScope? Scope, bool IsSuperUser)> LoadAsync(int userId, int? companyId, CancellationToken cancellationToken)
		{
			if (companyId is not int company) return ([], null, false);
			var isSuperUser = mSuperUserIds.Contains(userId);

			// The company's own copy of the menu when it has one, otherwise the standard menu.
			var scope = await MenuScope.LoadAsync(mRepository, company, cancellationToken);
			if (scope == null) return ([], null, isSuperUser);

			// A super user sees everything the company menu holds: hidden items and pages above the company level too, every action allowed.
			if (isSuperUser)
			{
				var everything = scope.Items.Select(i => new Role2MenuItem { ApplicationMenuItemId = i.Id, CanView = true, CanEdit = true, CanCreate = true, CanDelete = true }).ToList();
				return (everything.Count == 0 ? [] : MenuTreeBuilder.Build(scope.Items, everything, scope.Pages, includeHidden: true), scope, true);
			}

			// The role is read here, not taken from the token, so a changed role applies without a new login.
			var roleId = await mRepository.GetQueryable<User2Company>(m => m.CompanyId == company && m.UserId == userId)
				.AsNoTracking()
				.Select(m => (int?)m.PermissionRoleId)
				.FirstOrDefaultAsync(cancellationToken);
			if (roleId is not int role) return ([], scope, false);

			// The company's own rows for the role when it has any (its own role, or its override of a system role), otherwise the defaults.
			var itemIds = scope.RightsItemIds;
			var rows = await mRepository.GetQueryable<Role2MenuItem>(g => g.PermissionRoleId == role && itemIds.Contains(g.ApplicationMenuItemId) && (g.CompanyId == null || g.CompanyId == company))
				.AsNoTracking()
				.ToListAsync(cancellationToken);
			var grants = scope.Effective(rows, company).Where(g => g.CanView == true).ToList();

			// The items the company level excludes are not offered, with what is below them.
			return (grants.Count == 0 ? [] : MenuTreeBuilder.Build(scope.VisibleItems, grants, scope.Pages), scope, false);
		}

		private readonly IRepository mRepository;
		private readonly int[] mSuperUserIds;
	}
}
