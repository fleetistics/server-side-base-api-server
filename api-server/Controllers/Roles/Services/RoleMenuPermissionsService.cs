using api_server.Controllers.Menu.Services;
using api_server.Controllers.Roles.Dto;
using api_server.RoleGuards;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Permissions;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Roles.Services
{
	public enum SetRoleMenuPermissionsOutcome
	{
		Updated,
		/// <summary>No such role, or one the scope cannot use (another company's, or a company role on the portal-admin screen).</summary>
		RoleNotFound,
		/// <summary>An entry names an item that is not in the menu.</summary>
		UnknownMenuItem,
		/// <summary>Two entries name the same item.</summary>
		DuplicateMenuItem,
		/// <summary>The save would give a right the editor does not have.</summary>
		BeyondOwnRights,
		/// <summary>An entry names an item the default roles do not offer (<see cref="PortalAdminBranch"/>).</summary>
		PortalAdminItem,
	}

	/// <summary>
	/// The access rights of roles on the menu, in one of two scopes. With no company id: the defaults of the system roles (Role2MenuItem
	/// rows with CompanyId null), which every company without rows of its own uses. With a company id: what that company uses, i.e.
	/// its own roles and its overrides of the system roles; an override replaces the defaults of that role as a whole. The rights of an item
	/// that opens a page are those of the page (PermissionRole2ApplicationPage, same meaning of CompanyId), see <see cref="RoleRights"/>.
	/// </summary>
	public interface IRoleMenuPermissionsService
	{
		/// <summary>
		/// The roles of the scope (system roles only for the defaults; the system roles and the company's own for a company), with what
		/// each may do in the menu there.
		/// </summary>
		Task<IReadOnlyList<RoleSummaryDto>> ListRolesAsync(int? companyId, CancellationToken cancellationToken);

		/// <summary>The whole menu with the role's flags on it; null when the role does not exist in the scope.</summary>
		Task<RoleMenuPermissionsDto?> GetAsync(int? companyId, int roleId, CancellationToken cancellationToken, RightsEditor? editor = null);

		/// <summary>
		/// Replaces the role's flags on the menu in the scope. For the defaults, what the request lists is stored and everything else
		/// is taken away. For a company, every menu item is stored (false for what the request does not list), which makes the rows an override.
		/// </summary>
		/// <paramref name="editor"/>, for a company, limits what the save may add to the editor's own rights.
		Task<SetRoleMenuPermissionsOutcome> SetAsync(int? companyId, int roleId, SetRoleMenuPermissionsDto request, CancellationToken cancellationToken, RightsEditor? editor = null);

		/// <summary>Drops the company's rows for the role, so the role goes back to the defaults (an own role of the company is left with none).</summary>
		Task<SetRoleMenuPermissionsOutcome> ResetAsync(int companyId, int roleId, CancellationToken cancellationToken, RightsEditor? editor = null);
	}

	public sealed class RoleMenuPermissionsService : IRoleMenuPermissionsService
	{
		public RoleMenuPermissionsService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<IReadOnlyList<RoleSummaryDto>> ListRolesAsync(int? companyId, CancellationToken cancellationToken)
		{
			var roles = await UsableRoles(companyId)
				.AsNoTracking()
				.OrderBy(r => r.Id)
				.ToListAsync(cancellationToken);

			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			var hidden = companyId == null ? PortalAdminBranch.ItemIds(scope) : [];
			var menuItemIds = (scope?.ItemIds ?? []).Where(id => !hidden.Contains(id)).ToList();
			var rights = scope == null ? new RoleRights([], []) : await scope.LoadRightsAsync(mRepository, companyId, roleId: null, cancellationToken);
			var members = await mRepository.GetQueryable<User2Company>(m => companyId == null || m.CompanyId == companyId)
				.GroupBy(m => m.PermissionRoleId)
				.Select(g => new { RoleId = g.Key, Count = g.Count() })
				.ToDictionaryAsync(x => x.RoleId, x => x.Count, cancellationToken);

			return roles.Select(r =>
			{
				var rows = rights.ForRole(r.Id);
				var effective = (scope?.Effective(rows, companyId) ?? []).Where(g => !hidden.Contains(g.ApplicationMenuItemId)).ToList();
				return new RoleSummaryDto
				{
					Id = r.Id,
					Name = r.Name,
					Description = r.Description,
					IsSystem = r.CompanyId == null,
					IsOverridden = companyId is int company && rows.HasCompanyRows(company),
					MemberCount = members.GetValueOrDefault(r.Id),
					TotalMenus = menuItemIds.Count,
					ViewCount = effective.Count(g => g.CanView == true),
					CreateCount = effective.Count(g => g.CanCreate == true),
					EditCount = effective.Count(g => g.CanEdit == true),
					DeleteCount = effective.Count(g => g.CanDelete == true),
				};
			}).ToList();
		}

		public async Task<RoleMenuPermissionsDto?> GetAsync(int? companyId, int roleId, CancellationToken cancellationToken, RightsEditor? editor = null)
		{
			var role = await UsableRoles(companyId).AsNoTracking().SingleOrDefaultAsync(r => r.Id == roleId, cancellationToken);
			if (role == null) return null;

			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			var hidden = companyId == null ? PortalAdminBranch.ItemIds(scope) : [];
			var items = (scope?.VisibleItems ?? []).Where(i => !hidden.Contains(i.Id)).ToList();
			var rights = scope == null ? new RoleRights([], []) : await scope.LoadRightsAsync(mRepository, companyId, roleId, cancellationToken);
			var effective = (scope?.Effective(rights, companyId) ?? []).ToDictionary(g => g.ApplicationMenuItemId);
			var hiddenSet = effective.Values.Count(g => hidden.Contains(g.ApplicationMenuItemId) && (g.CanView == true || g.CanCreate == true || g.CanEdit == true || g.CanDelete == true));

			List<RoleMenuItemGrantDto>? own = null;
			if (editor is { IsSuperUser: false } && companyId is int forCompany && scope != null)
			{
				var mine = await RightsLimit.OfUserAsync(mRepository, scope, forCompany, editor.UserId, cancellationToken);
				own = items.Select(i => RightsLimit.Grant(i.Id, mine.GetValueOrDefault(RightsLimit.KeyOf(i)))).ToList();
			}

			return new RoleMenuPermissionsDto
			{
				RoleId = role.Id,
				RoleName = role.Name,
				IsSystem = role.CompanyId == null,
				IsOverridden = companyId is int company && rights.HasCompanyRows(company),
				Items = RoleMenuPermissionRules.BuildTree(items, effective),
				PortalAdminSetCount = companyId == null ? hiddenSet : null,
				OwnRights = own,
			};
		}

		public async Task<SetRoleMenuPermissionsOutcome> SetAsync(int? companyId, int roleId, SetRoleMenuPermissionsDto request, CancellationToken cancellationToken, RightsEditor? editor = null)
		{
			if (!await UsableRoles(companyId).AnyAsync(r => r.Id == roleId, cancellationToken)) return SetRoleMenuPermissionsOutcome.RoleNotFound;

			var requested = request.Items ?? [];
			if (requested.Select(g => g.ApplicationMenuItemId).Distinct().Count() != requested.Count) return SetRoleMenuPermissionsOutcome.DuplicateMenuItem;
			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			// The default roles leave the Portal Admin branch alone: it is neither saved nor taken away.
			var hidden = companyId == null ? PortalAdminBranch.ItemIds(scope) : [];
			if (requested.Any(g => hidden.Contains(g.ApplicationMenuItemId))) return SetRoleMenuPermissionsOutcome.PortalAdminItem;
			var menuItemIds = (scope?.ItemIds ?? []).Where(id => !hidden.Contains(id)).ToList();
			var known = menuItemIds.ToHashSet();
			if (requested.Any(g => !known.Contains(g.ApplicationMenuItemId))) return SetRoleMenuPermissionsOutcome.UnknownMenuItem;

			var wanted = (companyId == null
					? RoleMenuPermissionRules.Normalize(requested)
					: RoleMenuPermissionRules.FullSet(menuItemIds, requested))
				.ToDictionary(g => g.ApplicationMenuItemId);

			// An item with a page is stored as the rights of the page, the others as rights of the item. Role2MenuItem rows of items with a page
			// are not used any more and stay as they are.
			var items = (scope?.VisibleItems ?? []).Where(i => !hidden.Contains(i.Id)).ToList();
			if (editor != null && companyId is int forCompany && scope != null)
			{
				var after = wanted.Values.Select(g => new Role2MenuItem { ApplicationMenuItemId = g.ApplicationMenuItemId, CanView = g.CanView, CanCreate = g.CanCreate, CanEdit = g.CanEdit, CanDelete = g.CanDelete });
				if (!await WithinOwnRightsAsync(editor, scope, forCompany, roleId, RightsLimit.ByTarget(items, after), cancellationToken)) return SetRoleMenuPermissionsOutcome.BeyondOwnRights;
			}
			var wantedPages = RoleRights.PageGrants(items, wanted.Values).ToDictionary(p => p.PageId, p => p.Grant);
			var pageIds = items.Where(i => i.ApplicationPageId != null).Select(i => i.ApplicationPageId!.Value).Distinct().ToList();
			var withoutPageIds = items.Where(i => i.ApplicationPageId == null).Select(i => i.Id).ToList();
			foreach (var item in items.Where(i => i.ApplicationPageId != null)) wanted.Remove(item.Id);

			// Only this scope's rows of this menu are touched. Everything is one SaveChanges, so a role is never left half changed.
			var existing = await mRepository.GetQueryable<Role2MenuItem>(g => g.PermissionRoleId == roleId && g.CompanyId == companyId && withoutPageIds.Contains(g.ApplicationMenuItemId))
				.ToListAsync(cancellationToken);

			foreach (var row in existing)
			{
				if (wanted.Remove(row.ApplicationMenuItemId, out var grant))
				{
					row.CanView = grant.CanView;
					row.CanCreate = grant.CanCreate;
					row.CanEdit = grant.CanEdit;
					row.CanDelete = grant.CanDelete;
				}
				else
				{
					mRepository.Delete(row);
				}
			}

			var existingPages = await mRepository.GetQueryable<PermissionRole2ApplicationPage>(g => g.PermissionRoleId == roleId && g.CompanyId == companyId && pageIds.Contains(g.ApplicationPageId))
				.ToListAsync(cancellationToken);
			foreach (var row in existingPages)
			{
				if (wantedPages.Remove(row.ApplicationPageId, out var grant))
				{
					row.CanView = grant.CanView;
					row.CanCreate = grant.CanCreate;
					row.CanEdit = grant.CanEdit;
					row.CanDelete = grant.CanDelete;
				}
				else
				{
					mRepository.Delete(row);
				}
			}

			foreach (var grant in wanted.Values) mRepository.Create(RoleRights.ItemRow(roleId, companyId, grant));
			foreach (var (pageId, grant) in wantedPages) mRepository.Create(RoleRights.PageRow(roleId, companyId, pageId, grant));

			await mRepository.SaveAsync(cancellationToken);
			return SetRoleMenuPermissionsOutcome.Updated;
		}

		public async Task<SetRoleMenuPermissionsOutcome> ResetAsync(int companyId, int roleId, CancellationToken cancellationToken, RightsEditor? editor = null)
		{
			if (!await UsableRoles(companyId).AnyAsync(r => r.Id == roleId, cancellationToken)) return SetRoleMenuPermissionsOutcome.RoleNotFound;

			// A reset is a save of the defaults, so it is limited the same way.
			if (editor != null && await MenuScope.LoadAsync(mRepository, companyId, cancellationToken) is { } scope)
			{
				var stored = await scope.LoadRightsAsync(mRepository, companyId, roleId, cancellationToken);
				var defaults = MenuScope.EffectiveOn(scope.VisibleItems, scope.IsCopy, stored.OfCompany(null), companyId);
				if (!await WithinOwnRightsAsync(editor, scope, companyId, roleId, RightsLimit.ByTarget(scope.VisibleItems, defaults), cancellationToken)) return SetRoleMenuPermissionsOutcome.BeyondOwnRights;
			}

			var rows = await mRepository.GetQueryable<Role2MenuItem>(g => g.PermissionRoleId == roleId && g.CompanyId == companyId).ToListAsync(cancellationToken);
			mRepository.DeleteAll(rows);
			mRepository.DeleteAll(await mRepository.GetQueryable<PermissionRole2ApplicationPage>(g => g.PermissionRoleId == roleId && g.CompanyId == companyId).ToListAsync(cancellationToken));
			await mRepository.SaveAsync(cancellationToken);
			return SetRoleMenuPermissionsOutcome.Updated;
		}

		/// <summary>False (with the menu names in the editor) when the role would get a right it does not have now and the editor does not have.</summary>
		private async Task<bool> WithinOwnRightsAsync(RightsEditor editor, MenuScope scope, int companyId, int roleId, IReadOnlyDictionary<RightsLimit.Target, RightsLimit.Rights> after, CancellationToken cancellationToken)
		{
			editor.Refused = [];
			if (editor.IsSuperUser) return true;
			var stored = await scope.LoadRightsAsync(mRepository, companyId, roleId, cancellationToken);
			var before = RightsLimit.ByTarget(scope.VisibleItems, scope.Effective(stored, companyId));
			var mine = await RightsLimit.OfUserAsync(mRepository, scope, companyId, editor.UserId, cancellationToken);
			var beyond = RightsLimit.Beyond(after, before, mine);
			editor.Refused = RightsLimit.Names(scope.VisibleItems, beyond);
			return beyond.Count == 0;
		}

		/// <summary>The roles of the scope: the system roles for the defaults; those and the company's own for a company.</summary>
		private IQueryable<PermissionRole> UsableRoles(int? companyId) =>
			mRepository.GetQueryable<PermissionRole>(r => r.CompanyId == null || (companyId != null && r.CompanyId == companyId));

		private readonly IRepository mRepository;
	}
}
