using api_server.Controllers.Menu.Dto;
using api_server.Controllers.MenuEditor.Services;
using api_server.Controllers.Roles.Services;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Permissions;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Menu.Services
{
	public interface IMenuService
	{
		/// <summary>
		/// The menu the user sees in the company they are working in (what their role there may view, as a tree; empty when the user has no
		/// current company, no role in it, or the role may view nothing) and every page they may open.
		/// </summary>
		Task<MyMenuDto> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken);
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

		public async Task<MyMenuDto> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken)
		{
			// The company's own copy of the menu when it has one, otherwise the standard menu.
			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			var pages = await mRepository.GetQueryable<ApplicationPage>(p => p.ClientApplicationId == MenuEditorService.PortalClientApplicationId)
				.AsNoTracking().OrderBy(p => p.Path).ToListAsync(cancellationToken);

			// A super user sees everything the company menu holds: hidden items and pages above the company level too, every action allowed.
			if (companyId != null && mSuperUserIds.Contains(userId))
			{
				var everything = (scope?.Items ?? []).Select(i => new Role2MenuItem { ApplicationMenuItemId = i.Id, CanView = true, CanEdit = true, CanCreate = true, CanDelete = true }).ToList();
				return Result(scope == null ? [] : MenuTreeBuilder.Build(scope.Items, everything, scope.Pages, includeHidden: true), pages, pages);
			}

			// The role is read here, not taken from the token, so a changed role applies without a new login.
			var roleId = companyId == null ? null : await mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == userId)
				.AsNoTracking()
				.Select(m => (int?)m.PermissionRoleId)
				.FirstOrDefaultAsync(cancellationToken);

			// The company's own rows for the role when it has any (its own role, or its override of a system role), otherwise the defaults.
			var isOwn = false;
			List<Role2MenuItem> grants = [];
			if (scope != null && roleId is int role)
			{
				var rights = await scope.LoadRightsAsync(mRepository, companyId, role, cancellationToken);
				isOwn = companyId is int company && rights.HasCompanyRows(company);
				grants = scope.Effective(rights, companyId).Where(g => g.CanView == true).ToList();
			}

			var pageRows = await mRepository.GetQueryable<PermissionRole2ApplicationPage>(r => r.CompanyId == null || r.CompanyId == companyId)
				.AsNoTracking().ToListAsync(cancellationToken);
			// Pages the standard menu offers. One a company left out of its own menu does not become open to all by that.
			var standardMenuId = (await MenuScope.LoadTemplateMenuAsync(mRepository, cancellationToken))?.Id;
			var standardPages = (await mRepository.GetQueryable<ApplicationMenuItem>(i => i.MenuId == standardMenuId && i.ApplicationPageId != null)
				.AsNoTracking().Select(i => i.ApplicationPageId!.Value).ToListAsync(cancellationToken)).ToHashSet();
			var allowed = pages.Where(p => CompanyLevelRules.IsAllowed(p.CompanyPermissionLevelId, scope?.CompanyLevel) && MayOpen(p.Id, scope, grants, standardPages, pageRows, roleId, isOwn ? companyId : null)).ToList();

			// The items the company level excludes are not offered, with what is below them.
			return Result(scope == null || grants.Count == 0 ? [] : MenuTreeBuilder.Build(scope.VisibleItems, grants, scope.Pages), allowed, pages);
		}

		/// <summary>
		/// A page in the company's menu opens for a role that may view it there. For any other page the rights stored for the page count: the
		/// company's own when it has them for the role, else the defaults. A page that is in no menu and that nobody ever gave rights on
		/// (a detail page, a form, the profile) is open to all.
		/// </summary>
		private static bool MayOpen(int pageId, MenuScope? scope, List<Role2MenuItem> grants, HashSet<int> standardPages, List<PermissionRole2ApplicationPage> pageRows, int? roleId, int? ownCompanyId)
		{
			var items = (scope?.VisibleItems ?? []).Where(i => i.ApplicationPageId == pageId).Select(i => i.Id).ToList();
			if (items.Count > 0) return grants.Any(g => items.Contains(g.ApplicationMenuItemId));
			// In the menu, but below an item the company level excludes.
			if (scope?.Items.Any(i => i.ApplicationPageId == pageId) == true) return false;

			var rows = pageRows.Where(r => r.ApplicationPageId == pageId).ToList();
			if (rows.Count == 0) return !standardPages.Contains(pageId);
			var ofRole = rows.Where(r => r.PermissionRoleId == roleId).ToList();
			var row = (ownCompanyId == null ? null : ofRole.FirstOrDefault(r => r.CompanyId == ownCompanyId)) ?? ofRole.FirstOrDefault(r => r.CompanyId == null);
			return row?.CanView == true;
		}

		/// <summary>The pages as the portal needs them. A page whose file is gone from the portal is left out; an alias has no file, it gets that of its target.</summary>
		private static MyMenuDto Result(List<MenuItemDto> items, List<ApplicationPage> allowed, List<ApplicationPage> allPages)
		{
			var byId = allPages.ToDictionary(p => p.Id);
			return new MyMenuDto
			{
				Items = items,
				Pages = allowed.Where(p => p.AliasPageId != null || p.CodeSyncState != PageSyncState.Missing).Select(p => new AllowedPageDto
				{
					Id = p.Id,
					Path = p.Path,
					CodeComponentPath = p.AliasPageId == null ? p.CodeComponentPath : null,
					AliasComponentPath = p.AliasPageId is int target ? byId.GetValueOrDefault(target)?.CodeComponentPath : null,
					AliasJsonParameters = p.AliasPageId == null ? null : p.AliasJsonParameters,
				}).ToList(),
			};
		}

		private readonly IRepository mRepository;
		private readonly int[] mSuperUserIds;
	}
}
