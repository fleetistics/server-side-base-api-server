using api_server.Controllers.Menu.Services;
using api_server.Controllers.MenuEditor.Dto;
using api_server.Controllers.Roles.Services;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Permissions;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.MenuEditor.Services
{
	public enum MenuEditOutcome
	{
		Done,
		/// <summary>There is no standard menu (application_menu with OwnerCompanyId null) to edit or to copy.</summary>
		NoStandardMenu,
		/// <summary>The menu changed since the editor loaded it.</summary>
		VersionConflict,
		/// <summary>The items are not a valid menu; the result says what is wrong.</summary>
		Invalid,
	}

	public sealed record MenuEditResult(MenuEditOutcome Outcome, string? Error = null, MenuEditorDto? Editor = null);

	/// <summary>
	/// Edits menus. With no company id: the standard menu every company starts with. With a company id: that company's menu; the first
	/// save copies the standard menu into the company's own menu (items remember where they came from in SourceItemId, and the company's
	/// own access rights are moved to the copied items), later saves change the copy, and Reset throws the copy away.
	/// </summary>
	public interface IMenuEditorService
	{
		/// <summary>The menu with its pages; null when there is no standard menu.</summary>
		Task<MenuEditorDto?> GetAsync(int? companyId, CancellationToken cancellationToken);

		Task<MenuEditResult> SaveAsync(int? companyId, SaveMenuDto request, CancellationToken cancellationToken);

		/// <summary>Deletes the company's own copy, so it uses the standard menu again. Its own access rights on the copied items move back to the standard items.</summary>
		Task<MenuEditResult> ResetAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class MenuEditorService : IMenuEditorService
	{
		/// <summary>The client application whose pages the menu items open (the portal).</summary>
		public const short PortalClientApplicationId = 1;

		public MenuEditorService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<MenuEditorDto?> GetAsync(int? companyId, CancellationToken cancellationToken)
		{
			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			if (scope == null) return null;

			var pages = (await mRepository.GetQueryable<ApplicationPage>(p => p.ClientApplicationId == PortalClientApplicationId)
				.AsNoTracking().OrderBy(p => p.Path).ToListAsync(cancellationToken))
				.Where(p => companyId == null || CompanyLevelRules.IsAllowed(p.CompanyPermissionLevelId, scope.CompanyLevel)).ToList();

			return new MenuEditorDto
			{
				IsCustomized = scope.IsCopy,
				Version = VersionOf(scope.Menu),
				Items = scope.VisibleItems.OrderBy(i => i.OrderBy ?? short.MaxValue).ThenBy(i => i.Id).Select(i => new MenuEditItemDto
				{
					Id = i.Id,
					ParentId = i.ParentId,
					Title = i.Title,
					Description = i.Description,
					Icon = i.Icon,
					DividerBefore = i.DividerBefore ?? false,
					DividerAfter = i.DividerAfter ?? false,
					IsVisible = !MenuItemStatus.IsHidden(i.StatusId),
					PageId = i.ApplicationPageId,
					Path = i.Path,
				}).ToList(),
				Pages = pages.Select(p => new MenuEditPageDto
				{
					Id = p.Id,
					Path = p.Path,
					Title = p.Title,
					IsMissing = p.CodeSyncState == PageSyncState.Missing,
					IsNotForMenu = p.IsNotForMenu == true,
					CompanyPermissionLevelId = p.CompanyPermissionLevelId,
				}).ToList(),
			};
		}

		public async Task<MenuEditResult> SaveAsync(int? companyId, SaveMenuDto request, CancellationToken cancellationToken)
		{
			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			if (scope == null) return new MenuEditResult(MenuEditOutcome.NoStandardMenu);
			if (request.Version != VersionOf(scope.Menu)) return new MenuEditResult(MenuEditOutcome.VersionConflict);

			var items = request.Items ?? [];
			var pageIds = (await mRepository.GetQueryable<ApplicationPage>(p => p.ClientApplicationId == PortalClientApplicationId)
				.AsNoTracking().Select(p => new { p.Id, p.CompanyPermissionLevelId }).ToListAsync(cancellationToken))
				.Where(p => companyId == null || CompanyLevelRules.IsAllowed(p.CompanyPermissionLevelId, scope.CompanyLevel)).Select(p => p.Id).ToHashSet();
			var error = MenuEditRules.Validate(items, scope.ItemIds.ToHashSet(), pageIds);
			if (error != null) return new MenuEditResult(MenuEditOutcome.Invalid, error);

			// The menu, its items and the access rights that follow them change together or not at all. An explicit transaction has to run
			// inside the execution strategy, which may re-run the block, hence the cleared tracker and fresh entities on every attempt.
			var db = mRepository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				await ApplyAsync(companyId, scope, items, cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});

			db.ChangeTracker.Clear();
			return new MenuEditResult(MenuEditOutcome.Done, Editor: await GetAsync(companyId, cancellationToken));
		}

		public async Task<MenuEditResult> ResetAsync(int companyId, CancellationToken cancellationToken)
		{
			var scope = await MenuScope.LoadAsync(mRepository, companyId, cancellationToken);
			if (scope == null) return new MenuEditResult(MenuEditOutcome.NoStandardMenu);

			if (scope.IsCopy)
			{
				var db = mRepository.DbContext;
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

					var menu = await mRepository.GetQueryable<ApplicationMenu>(m => m.Id == scope.Menu.Id).SingleAsync(cancellationToken);
					var copied = await mRepository.GetQueryable<ApplicationMenuItem>(i => i.MenuId == menu.Id).ToListAsync(cancellationToken);
					var copiedIds = copied.Select(i => i.Id).ToList();
					var sourceOf = copied.ToDictionary(i => i.Id, i => i.SourceItemId);

					// The company's own rights follow the items back to the standard menu; rights on items it added itself have nowhere to go.
					var rows = await mRepository.GetQueryable<Role2MenuItem>(g => g.CompanyId == companyId && copiedIds.Contains(g.ApplicationMenuItemId)).ToListAsync(cancellationToken);
					foreach (var row in rows)
					{
						if (sourceOf[row.ApplicationMenuItemId] is int source) row.ApplicationMenuItemId = source;
						else mRepository.Delete(row);
					}
					mRepository.DeleteAll(copied);
					mRepository.Delete(menu);
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
				db.ChangeTracker.Clear();
			}

			return new MenuEditResult(MenuEditOutcome.Done, Editor: await GetAsync(companyId, cancellationToken));
		}

		private async Task ApplyAsync(int? companyId, MenuScope scope, IReadOnlyList<MenuEditItemDto> requested, CancellationToken cancellationToken)
		{
			var fork = companyId != null && !scope.IsCopy;

			// Items the company level excludes are not in the request. They stay as they are, after the visible siblings, so a later upgrade of
			// the company brings them back; they go with their parent when the company deletes it.
			requested = [.. requested, .. CarriedExcluded(scope.Items, scope.Excluded, requested)];

			// The items and rights as they were, for the items that get another page (or lose theirs) below.
			var itemsBefore = scope.Items.ToDictionary(i => i.Id);
			var pagesBefore = scope.Items.Where(i => i.ApplicationPageId != null).Select(i => i.ApplicationPageId!.Value).ToHashSet();
			var rightsBefore = await MenuScope.LoadRightsAsync(mRepository, scope.Items, companyId, roleId: null, cancellationToken);

			ApplicationMenu menu;
			List<ApplicationMenuItem> existing;
			if (fork)
			{
				menu = new ApplicationMenu { MenuKind = scope.Menu.MenuKind, Name = scope.Menu.Name, OwnerCompanyId = companyId, LatestUpdate = DateTime.UtcNow };
				mRepository.Create(menu);
				await mRepository.SaveAsync(cancellationToken);
				existing = [];
			}
			else
			{
				menu = await mRepository.GetQueryable<ApplicationMenu>(m => m.Id == scope.Menu.Id).SingleAsync(cancellationToken);
				menu.LatestUpdate = DateTime.UtcNow;
				existing = await mRepository.GetQueryable<ApplicationMenuItem>(i => i.MenuId == menu.Id).ToListAsync(cancellationToken);
			}

			var byRequestId = new Dictionary<int, ApplicationMenuItem>();
			if (!fork)
			{
				var kept = requested.Where(r => r.Id > 0).Select(r => r.Id).ToHashSet();
				var removed = existing.Where(e => !kept.Contains(e.Id)).ToList();
				if (removed.Count > 0)
				{
					var removedIds = removed.Select(e => e.Id).ToList();
					mRepository.DeleteAll(await mRepository.GetQueryable<Role2MenuItem>(g => removedIds.Contains(g.ApplicationMenuItemId)).ToListAsync(cancellationToken));
					mRepository.DeleteAll(removed);
				}
				foreach (var item in existing.Where(e => kept.Contains(e.Id))) byRequestId[item.Id] = item;
			}

			foreach (var request in requested)
			{
				if (!byRequestId.TryGetValue(request.Id, out var item))
				{
					item = new ApplicationMenuItem { MenuId = menu.Id, SourceItemId = fork && request.Id > 0 ? request.Id : null, Title = request.Title.Trim() };
					mRepository.Create(item);
					byRequestId[request.Id] = item;
				}
				item.Description = MenuEditRules.Clean(request.Description);
				item.Icon = MenuEditRules.Clean(request.Icon);
				item.DividerBefore = request.DividerBefore;
				item.DividerAfter = request.DividerAfter;
				item.StatusId = request.IsVisible ? MenuItemStatus.Visible : MenuItemStatus.Hidden;
				item.ApplicationPageId = request.PageId;
				item.Path = request.PageId != null ? null : MenuEditRules.Clean(request.Path);
			}
			await mRepository.SaveAsync(cancellationToken); // gives the new items their ids

			foreach (var siblings in requested.GroupBy(r => r.ParentId))
			{
				var order = 0;
				foreach (var request in siblings)
				{
					var item = byRequestId[request.Id];
					item.ParentId = request.ParentId is int parent ? byRequestId[parent].Id : null;
					item.OrderBy = (short)++order;
				}
			}
			await mRepository.SaveAsync(cancellationToken);

			if (fork)
			{
				// The company's own rights (its roles, its overrides of system roles) pointed at standard items; they follow the copies.
				var rows = await mRepository.GetQueryable<Role2MenuItem>(g => g.CompanyId == companyId).ToListAsync(cancellationToken);
				foreach (var row in rows)
				{
					if (row.ApplicationMenuItemId > 0 && byRequestId.TryGetValue(row.ApplicationMenuItemId, out var copy) && copy.SourceItemId == row.ApplicationMenuItemId) row.ApplicationMenuItemId = copy.Id;
					else mRepository.Delete(row);
				}
				await mRepository.SaveAsync(cancellationToken);
			}

			// The rights of new items and of items whose page changed. The others keep theirs: they are the page's, or the item's own.
			var menuItems = byRequestId.Values.ToList();
			var isCopy = fork || scope.IsCopy;
			foreach (var request in MenuEditRules.ParentsFirst(requested))
			{
				var item = byRequestId[request.Id];
				var before = itemsBefore.GetValueOrDefault(request.Id);
				if (before != null && before.ApplicationPageId == item.ApplicationPageId) continue;
				// A page that was in the menu already has the rights somebody gave it there.
				if (item.ApplicationPageId is int pageId && pagesBefore.Contains(pageId)) continue;

				if (before == null)
				{
					if (request.ParentId is int parentRequestId) await GrantAsync(companyId, menuItems, isCopy, item, (effective, _) => ViewLike(effective, byRequestId[parentRequestId].Id), cancellationToken);
				}
				else if (companyId == null)
				{
					await CarryRightsAsync(before, item, cancellationToken);
				}
				else
				{
					// Rows the item had before it opened a page would count again.
					if (item.ApplicationPageId == null) await DeleteItemRowsAsync(item.Id, cancellationToken);
					var had = rightsBefore.RoleIds.ToDictionary(r => r, r => MenuScope.EffectiveOn(scope.Items, scope.IsCopy, rightsBefore.ForRole(r), companyId).SingleOrDefault(g => g.ApplicationMenuItemId == before.Id));
					await GrantAsync(companyId, menuItems, isCopy, item, (_, role) => had.GetValueOrDefault(role), cancellationToken);
				}
			}
		}

		/// <summary>The excluded items to carry over unchanged: those whose parent is still in the menu (in the request or itself carried).</summary>
		public static List<MenuEditItemDto> CarriedExcluded(IReadOnlyCollection<ApplicationMenuItem> items, IReadOnlySet<int> excluded, IReadOnlyList<MenuEditItemDto> requested)
		{
			if (excluded.Count == 0) return [];

			var alive = requested.Select(r => r.Id).ToHashSet();
			var pending = items.Where(i => excluded.Contains(i.Id)).OrderBy(i => i.OrderBy ?? short.MaxValue).ThenBy(i => i.Id).ToList();
			var carried = new List<ApplicationMenuItem>();
			for (var changed = true; changed;)
			{
				changed = false;
				foreach (var item in pending.ToList())
				{
					if (item.ParentId is int parentId && !alive.Contains(parentId)) continue;
					alive.Add(item.Id);
					carried.Add(item);
					pending.Remove(item);
					changed = true;
				}
			}

			return carried.Select(i => new MenuEditItemDto
			{
				Id = i.Id,
				ParentId = i.ParentId,
				Title = i.Title,
				Description = i.Description,
				Icon = i.Icon,
				DividerBefore = i.DividerBefore ?? false,
				DividerAfter = i.DividerAfter ?? false,
				IsVisible = !MenuItemStatus.IsHidden(i.StatusId),
				PageId = i.ApplicationPageId,
				Path = i.Path,
			}).ToList();
		}

		private static Role2MenuItem? ViewLike(IReadOnlyDictionary<int, Role2MenuItem> effective, int parentId) =>
			effective.TryGetValue(parentId, out var parent) && parent.CanView == true ? new Role2MenuItem { CanView = true } : null;

		/// <summary>
		/// Gives the roles rights on an item that is new or whose page changed: a new item is seen by the roles that see its parent, a changed
		/// one keeps what it had. A page that already has rights keeps those instead. In the standard menu that is one more default row. In a
		/// company's menu a role with rights of its own gets one more row; a role that only uses the defaults gets its defaults written out as
		/// its own rights first (an override lists everything), which is the price of a company-only right that no default can name.
		/// </summary>
		private async Task GrantAsync(int? companyId, List<ApplicationMenuItem> menuItems, bool isCopy, ApplicationMenuItem item,
			Func<IReadOnlyDictionary<int, Role2MenuItem>, int, Role2MenuItem?> wantedFor, CancellationToken cancellationToken)
		{
			var rights = await MenuScope.LoadRightsAsync(mRepository, menuItems, companyId, roleId: null, cancellationToken);
			var pageHasDefaults = item.ApplicationPageId != null && rights.Pages.Any(r => r.ApplicationPageId == item.ApplicationPageId && r.CompanyId == null);

			foreach (var role in await ExistingRolesAsync(rights.RoleIds, cancellationToken))
			{
				var roleRights = rights.ForRole(role);
				var isOwn = companyId is int company && roleRights.HasCompanyRows(company);
				if (isOwn ? item.ApplicationPageId != null && roleRights.Pages.Any(r => r.ApplicationPageId == item.ApplicationPageId && r.CompanyId == companyId) : pageHasDefaults) continue;

				var effective = MenuScope.EffectiveOn(menuItems, isCopy, roleRights, companyId).ToDictionary(r => r.ApplicationMenuItemId);
				var wanted = wantedFor(effective, role);
				if (wanted?.CanView != true) continue;

				var row = new Role2MenuItem { ApplicationMenuItemId = item.Id, CanView = true, CanCreate = wanted.CanCreate, CanEdit = wanted.CanEdit, CanDelete = wanted.CanDelete };
				List<Role2MenuItem> rows = companyId == null || isOwn
					? [row]
					: menuItems.Select(i => i.Id == item.Id ? row : effective.GetValueOrDefault(i.Id) ?? new Role2MenuItem { ApplicationMenuItemId = i.Id }).ToList();
				RoleRights.CreateRows(mRepository, role, companyId, menuItems, rows);
			}
			await mRepository.SaveAsync(cancellationToken);
		}

		/// <summary>
		/// The rights of a standard item whose page changed follow it, the defaults and those of every company: from the old page or the item
		/// itself to the new page or the item itself. A page that already has rights keeps those instead. The old page keeps its rights too.
		/// </summary>
		private async Task CarryRightsAsync(ApplicationMenuItem before, ApplicationMenuItem item, CancellationToken cancellationToken)
		{
			if (item.ApplicationPageId is int page && await mRepository.GetQueryable<PermissionRole2ApplicationPage>(r => r.ApplicationPageId == page).AnyAsync(cancellationToken)) return;

			var had = before.ApplicationPageId is int oldPage
				? (await mRepository.GetQueryable<PermissionRole2ApplicationPage>(r => r.ApplicationPageId == oldPage).AsNoTracking().ToListAsync(cancellationToken))
					.Select(r => new Role2MenuItem { PermissionRoleId = r.PermissionRoleId, CompanyId = r.CompanyId, ApplicationMenuItemId = item.Id, CanView = r.CanView, CanCreate = r.CanCreate, CanEdit = r.CanEdit, CanDelete = r.CanDelete }).ToList()
				: await mRepository.GetQueryable<Role2MenuItem>(r => r.ApplicationMenuItemId == item.Id).AsNoTracking().ToListAsync(cancellationToken);

			// Rows the item had before it opened a page would count again.
			if (item.ApplicationPageId == null) await DeleteItemRowsAsync(item.Id, cancellationToken);
			var roles = await ExistingRolesAsync(had.Select(r => r.PermissionRoleId).Distinct().ToList(), cancellationToken);
			foreach (var row in had.Where(r => roles.Contains(r.PermissionRoleId))) RoleRights.CreateRows(mRepository, row.PermissionRoleId, row.CompanyId, [item], [row]);
			await mRepository.SaveAsync(cancellationToken);
		}

		/// <summary>Those of the roles that still exist: Role2MenuItem has no foreign key, so it can hold rows of a deleted role, and the page table cannot.</summary>
		private Task<List<int>> ExistingRolesAsync(IReadOnlyList<int> roleIds, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<PermissionRole>(r => roleIds.Contains(r.Id)).AsNoTracking().OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(cancellationToken);

		private async Task DeleteItemRowsAsync(int itemId, CancellationToken cancellationToken)
		{
			mRepository.DeleteAll(await mRepository.GetQueryable<Role2MenuItem>(r => r.ApplicationMenuItemId == itemId).ToListAsync(cancellationToken));
			await mRepository.SaveAsync(cancellationToken);
		}

		private static string VersionOf(ApplicationMenu menu) => menu.LatestUpdate.Ticks.ToString();

		private readonly IRepository mRepository;
	}
}
