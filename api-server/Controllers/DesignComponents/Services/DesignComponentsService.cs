using api_server.Controllers.MenuEditor.Services;
using db_model.AiDevelopment;
using db_model.AppDevelopment;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.DesignComponents
{
	/// <summary>What saving the pages of a route answered. The controller maps each one to its status and code.</summary>
	public enum DesignRoutePagesOutcome
	{
		Done,
		/// <summary>The caller's company is not an operator (level SiteOwner). 403.</summary>
		SiteOwnerOnly,
		/// <summary>The route is unknown or removed. 404.</summary>
		DesignRouteNotFound,
		/// <summary>The stored pages differ from the expected ones, or a link changed while saving. 409.</summary>
		DesignRoutePagesChanged,
		/// <summary>An added page does not exist or is not a portal page. 400, field PageIds.</summary>
		PageNotFound,
		/// <summary>A page is added to a route that has no component to link it with. 409.</summary>
		DesignComponentNotFound,
	}

	/// <summary>What saving a route's area, stage and statuses answered. The controller maps each one to its status and code.</summary>
	public enum DesignRouteOutcome
	{
		Done,
		/// <summary>The caller's company is not an operator (level SiteOwner). 403.</summary>
		SiteOwnerOnly,
		/// <summary>The route is unknown or removed. 404.</summary>
		DesignRouteNotFound,
		/// <summary>A stored value differs from the expected one, or a row changed while saving. 409.</summary>
		DesignRouteChanged,
		/// <summary>A component status is sent for a route that has no component. 409.</summary>
		DesignComponentNotFound,
		/// <summary>The new area does not exist. 400, field AiDesignAreaId.</summary>
		DesignAreaNotFound,
	}

	public interface IDesignComponentsService
	{
		/// <summary>The design routes that are not removed, of all designs or of one; an unknown design gives an empty list and zero totals.</summary>
		Task<DesignComponentsDto> ListAsync(int? aiDesignId, CancellationToken cancellationToken);

		/// <summary>Makes the route's active links match PageIds. A failure saves nothing.</summary>
		Task<DesignRoutePagesOutcome> SetRoutePagesAsync(int callerCompanyId, int routeId, DesignRoutePagesPutDto request, CancellationToken cancellationToken);

		/// <summary>Sets the route's area, stage and status and its component's status. A failure saves nothing.</summary>
		Task<DesignRouteOutcome> UpdateRouteAsync(int callerCompanyId, int routeId, DesignRoutePutDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Reads the imported design routes with their components, areas, parent menus, migrated pages and the dates of their last
	/// migration and design update; edits which pages a route is linked to, and a route's area, stage and statuses. A route
	/// is migrated when an active link names the route itself; a link to its component alone does not count, because components are
	/// shared between routes. Links are never deleted: a page taken out keeps its row as Replaced or Removed.
	/// </summary>
	public sealed class DesignComponentsService : IDesignComponentsService
	{
		public DesignComponentsService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<DesignComponentsDto> ListAsync(int? aiDesignId, CancellationToken cancellationToken)
		{
			var routes = await mRepository.GetQueryable<aidRouteItem>(r => r.UpdateKind != EaidRouteItemUpdateKind.Removed && (aiDesignId == null || r.AiDesignId == aiDesignId))
				.AsNoTracking()
				.Select(r => new { r.Id, r.AiDesignId, r.RouteKey, r.ComponentName, r.RouteJsonParameters, r.AiDesignAreaId, r.MigrationStage, r.StatusId, r.AiDesignUpdateId })
				.ToListAsync(cancellationToken);
			var components = await mRepository.GetQueryable<aidComponent>(c => aiDesignId == null || c.AiDesignId == aiDesignId)
				.AsNoTracking()
				.ToListAsync(cancellationToken);
			var links = await mRepository.GetQueryable<AidComponent2ApplicationPage>(l => l.StatusId == EAidComponent2ApplicationPageStatus.Active && l.AidRouteItemId != null)
				.AsNoTracking()
				.Join(mRepository.GetQueryable<ApplicationPage>(p => true), l => l.ApplicationPageId, p => p.Id,
					(l, p) => new { RouteId = l.AidRouteItemId!.Value, PageId = p.Id, p.Path, p.Title })
				.ToListAsync(cancellationToken);
			// Only the date: the change log of an update can be large.
			var designDates = await mRepository.GetQueryable<AiDesignUpdate>(u => true)
				.AsNoTracking()
				.Select(u => new { u.Id, u.Date })
				.ToDictionaryAsync(u => u.Id, u => (DateTime?)u.Date, cancellationToken);
			// The newest work item, of any kind, that is not cancelled and names one of the route's linked pages.
			var workDates = await mRepository.GetQueryable<AidComponent2ApplicationPage>(l => l.StatusId == EAidComponent2ApplicationPageStatus.Active && l.AidRouteItemId != null)
				.AsNoTracking()
				.Join(mRepository.GetQueryable<DevWorkItem2AppPage>(w => true), l => l.ApplicationPageId, w => w.ApplicationPageId,
					(l, w) => new { RouteId = l.AidRouteItemId!.Value, w.DevWorkItemId })
				.Join(mRepository.GetQueryable<DevWorkItem>(i => i.StatusId != EDevWorkItemStatus.Cancelled), w => w.DevWorkItemId, i => i.Id,
					(w, i) => new { w.RouteId, i.Date })
				.GroupBy(x => x.RouteId)
				.Select(g => new { RouteId = g.Key, Date = g.Max(x => x.Date) })
				.ToDictionaryAsync(x => x.RouteId, x => (DateTime?)x.Date, cancellationToken);
			var menuItems = await mRepository.GetQueryable<aidMenuItem>(m => m.UpdateKind != EaidMenuItemUpdateKind.Removed && (aiDesignId == null || m.AiDesignId == aiDesignId))
				.AsNoTracking()
				.ToListAsync(cancellationToken);
			var areas = await mRepository.GetQueryable<AidArea>(a => true)
				.AsNoTracking()
				.OrderBy(a => a.Name).ThenBy(a => a.Id)
				.Select(a => new DesignAreaDto { Id = a.Id, Name = a.Name })
				.ToListAsync(cancellationToken);

			var componentByName = components.GroupBy(c => (c.AiDesignId, c.ComponentName))
				.ToDictionary(g => g.Key, PickComponent);
			var routeCounts = routes.GroupBy(r => (r.AiDesignId, r.ComponentName)).ToDictionary(g => g.Key, g => g.Count());
			var areaNames = areas.ToDictionary(a => a.Id, a => a.Name);
			var menuById = menuItems.ToDictionary(m => m.Id);
			var menuByRoute = menuItems.GroupBy(m => (m.AiDesignId, m.RouteKey))
				.ToDictionary(g => g.Key, g => g.MinBy(m => m.Id)!);
			var pages = links.GroupBy(l => l.RouteId)
				.ToDictionary(g => g.Key, g => g.DistinctBy(l => l.PageId)
					.OrderBy(l => l.Path, StringComparer.Ordinal).ThenBy(l => l.PageId)
					.Select(l => new DesignRoutePageDto { Id = l.PageId, Path = l.Path, Title = l.Title })
					.ToList());

			var items = routes
				.OrderBy(r => r.RouteKey, StringComparer.Ordinal).ThenBy(r => r.Id)
				.Select(r =>
				{
					var component = componentByName.GetValueOrDefault((r.AiDesignId, r.ComponentName));
					var (menuState, parentMenu) = ParentMenu(menuByRoute.GetValueOrDefault((r.AiDesignId, r.RouteKey)), menuById);
					// The later of the route's own update and its component's; Max skips a missing one.
					var designUpdatedAt = new[]
					{
						designDates.GetValueOrDefault(r.AiDesignUpdateId),
						component == null ? null : designDates.GetValueOrDefault(component.AiDesignUpdateId),
					}.Max();
					var migratedAt = workDates.GetValueOrDefault(r.Id);
					return new DesignRouteDto
					{
						Id = r.Id,
						RouteKey = r.RouteKey,
						ComponentId = component?.Id,
						ComponentName = r.ComponentName,
						RouteJsonParameters = r.RouteJsonParameters,
						Pages = pages.GetValueOrDefault(r.Id) ?? [],
						AreaId = r.AiDesignAreaId,
						AreaName = r.AiDesignAreaId is { } areaId ? areaNames.GetValueOrDefault(areaId) : null,
						MigrationStage = r.MigrationStage,
						StatusId = r.StatusId,
						ComponentStatusId = component?.StatusId,
						ComponentRouteCount = component == null ? 0 : routeCounts[(r.AiDesignId, r.ComponentName)],
						ParentMenuState = menuState,
						ParentMenu = parentMenu,
						DesignUpdatedAt = designUpdatedAt,
						MigratedAt = migratedAt,
						IsDesignUpdatedAfterMigration = designUpdatedAt > migratedAt,
					};
				})
				.ToList();

			var migrated = items.Count(i => i.Pages.Count > 0);
			var updatedAfterMigration = items.Count(i => i.IsDesignUpdatedAfterMigration);
			return new DesignComponentsDto
			{
				Summary = new DesignComponentsSummaryDto
				{
					TotalRoutes = items.Count,
					MigratedRoutes = migrated,
					MigratedPercent = items.Count == 0 ? 0m : Math.Round(migrated * 100m / items.Count, 1, MidpointRounding.AwayFromZero),
					UpdatedAfterMigrationRoutes = updatedAfterMigration,
					UpdatedAfterMigrationPercent = migrated == 0 ? 0m : Math.Round(updatedAfterMigration * 100m / migrated, 1, MidpointRounding.AwayFromZero),
				},
				Items = items,
				Areas = areas,
			};
		}

		public async Task<DesignRoutePagesOutcome> SetRoutePagesAsync(int callerCompanyId, int routeId, DesignRoutePagesPutDto request, CancellationToken cancellationToken)
		{
			if (!await IsOperatorAsync(callerCompanyId, cancellationToken)) return DesignRoutePagesOutcome.SiteOwnerOnly;
			return await SaveInTransactionAsync(() => ApplyRoutePagesAsync(routeId, request, cancellationToken),
				DesignRoutePagesOutcome.Done, DesignRoutePagesOutcome.DesignRoutePagesChanged, cancellationToken);
		}

		public async Task<DesignRouteOutcome> UpdateRouteAsync(int callerCompanyId, int routeId, DesignRoutePutDto request, CancellationToken cancellationToken)
		{
			if (!await IsOperatorAsync(callerCompanyId, cancellationToken)) return DesignRouteOutcome.SiteOwnerOnly;
			return await SaveInTransactionAsync(() => ApplyRouteAsync(routeId, request, cancellationToken),
				DesignRouteOutcome.Done, DesignRouteOutcome.DesignRouteChanged, cancellationToken);
		}

		private async Task<bool> IsOperatorAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken)
				== CompanyPermissionLevel.SiteOwner;

		/// <summary>
		/// Runs a save in one transaction, committed only when it answers done; a row changed under an update answers conflict.
		/// </summary>
		private async Task<T> SaveInTransactionAsync<T>(Func<Task<T>> apply, T done, T conflict, CancellationToken cancellationToken) where T : struct, Enum
		{
			var db = mRepository.DbContext;
			var outcome = done;
			try
			{
				// The block may run again (execution strategy), so its state is reset at the start.
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					outcome = done;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					outcome = await apply();
					if (EqualityComparer<T>.Default.Equals(outcome, done)) await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				outcome = conflict;
			}
			db.ChangeTracker.Clear();
			return outcome;
		}

		/// <summary>
		/// The body of the route save, inside the caller's transaction. The route row is locked first, then the components with its
		/// name (the links save takes the route first too), and only values read under those locks are compared.
		/// </summary>
		private async Task<DesignRouteOutcome> ApplyRouteAsync(int routeId, DesignRoutePutDto request, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var route = (await db.Set<aidRouteItem>().FromSql($"SELECT * FROM aid_route_item WHERE \"Id\" = {routeId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
			if (route == null || route.UpdateKind == EaidRouteItemUpdateKind.Removed) return DesignRouteOutcome.DesignRouteNotFound;

			var candidates = await db.Set<aidComponent>()
				.FromSql($"SELECT * FROM aid_component WHERE \"AiDesignId\" = {route.AiDesignId} AND \"ComponentName\" = {route.ComponentName} ORDER BY \"Id\" FOR UPDATE")
				.ToListAsync(cancellationToken);
			// The names are compared again here: the list matches them exactly, the database collation may not.
			var matching = candidates.Where(c => c.ComponentName == route.ComponentName).ToList();
			var component = matching.Count == 0 ? null : PickComponent(matching);

			if (route.AiDesignAreaId != request.ExpectedAiDesignAreaId || route.MigrationStage != request.ExpectedMigrationStage
				|| route.StatusId != request.ExpectedStatusId || component?.StatusId != request.ExpectedComponentStatusId) return DesignRouteOutcome.DesignRouteChanged;
			if (request.ComponentStatusId != null && component == null) return DesignRouteOutcome.DesignComponentNotFound;

			// The ranges are validated on the request, so the casts cannot overflow.
			var areaId = (short?)request.AiDesignAreaId;
			if (areaId != route.AiDesignAreaId && areaId != null
				&& !await mRepository.GetQueryable<AidArea>(a => a.Id == areaId).AnyAsync(cancellationToken)) return DesignRouteOutcome.DesignAreaNotFound;

			// Only values that differ mark their column as modified, so only those are written.
			route.AiDesignAreaId = areaId;
			route.MigrationStage = (short?)request.MigrationStage;
			route.StatusId = (short)request.StatusId!.Value;
			if (component != null && request.ComponentStatusId is { } componentStatusId) component.StatusId = (short)componentStatusId;
			await mRepository.SaveAsync(cancellationToken);
			return DesignRouteOutcome.Done;
		}

		/// <summary>The body of the save, inside the caller's transaction. Nothing is written unless every check passes.</summary>
		private async Task<DesignRoutePagesOutcome> ApplyRoutePagesAsync(int routeId, DesignRoutePagesPutDto request, CancellationToken cancellationToken)
		{
			// The route row is locked first: a parallel save waits here, then reads the winner's links and answers that they changed.
			var locked = await mRepository.DbContext.Set<aidRouteItem>().FromSql($"SELECT * FROM aid_route_item WHERE \"Id\" = {routeId} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken);
			var route = locked.SingleOrDefault();
			if (route == null || route.UpdateKind == EaidRouteItemUpdateKind.Removed) return DesignRoutePagesOutcome.DesignRouteNotFound;

			// Tracked: the rows of pages taken out are updated, and LatestUpdate guards them against a newer write.
			var links = await mRepository.GetQueryable<AidComponent2ApplicationPage>(l => l.AidRouteItemId == routeId && l.StatusId == EAidComponent2ApplicationPageStatus.Active)
				.ToListAsync(cancellationToken);
			var current = links.Select(l => l.ApplicationPageId).ToHashSet();
			if (!current.SetEquals(request.ExpectedPageIds)) return DesignRoutePagesOutcome.DesignRoutePagesChanged;

			var added = request.PageIds.Except(current).ToList();
			var removed = current.Except(request.PageIds).ToHashSet();
			var componentId = 0;
			if (added.Count > 0)
			{
				var found = await mRepository.GetQueryable<ApplicationPage>(p => added.Contains(p.Id) && p.ClientApplicationId == MenuEditorService.PortalClientApplicationId)
					.CountAsync(cancellationToken);
				if (found != added.Count) return DesignRoutePagesOutcome.PageNotFound;

				var candidates = await mRepository.GetQueryable<aidComponent>(c => c.AiDesignId == route.AiDesignId && c.ComponentName == route.ComponentName)
					.AsNoTracking()
					.ToListAsync(cancellationToken);
				// The names are compared again here: the list matches them exactly, the database collation may not.
				var matching = candidates.Where(c => c.ComponentName == route.ComponentName).ToList();
				if (matching.Count == 0) return DesignRoutePagesOutcome.DesignComponentNotFound;
				componentId = PickComponent(matching).Id;
			}
			if (added.Count == 0 && removed.Count == 0) return DesignRoutePagesOutcome.Done;

			var closedStatus = added.Count > 0 ? EAidComponent2ApplicationPageStatus.Replaced : EAidComponent2ApplicationPageStatus.Removed;
			foreach (var link in links.Where(l => removed.Contains(l.ApplicationPageId))) link.StatusId = closedStatus;
			foreach (var pageId in added)
			{
				mRepository.Create(new AidComponent2ApplicationPage
				{
					ApplicationPageId = pageId,
					AidComponentId = componentId,
					AidRouteItemId = routeId,
					StatusId = EAidComponent2ApplicationPageStatus.Active,
				});
			}
			await mRepository.SaveAsync(cancellationToken);
			return DesignRoutePagesOutcome.Done;
		}

		/// <summary>Which of the components with a route's name stands for it: a live one before a removed one, then the oldest.</summary>
		private static aidComponent PickComponent(IEnumerable<aidComponent> candidates) =>
			candidates.OrderBy(c => c.UpdateKind == EaidComponentUpdateKind.Removed).ThenBy(c => c.Id).First();

		/// <summary>
		/// The state and path of the labels above a route's menu item (null: the route has none). The items given are the live ones,
		/// so the walk up stops at a missing or removed parent, and also at an item already visited.
		/// </summary>
		private static (int State, string? Path) ParentMenu(aidMenuItem? item, IReadOnlyDictionary<int, aidMenuItem> liveItems)
		{
			if (item == null) return (DesignParentMenuState.NotInMenu, null);

			var labels = new List<string>();
			var visited = new HashSet<int> { item.Id };
			var current = item;
			while (current.ParentId is { } parentId && visited.Add(parentId)
				&& liveItems.TryGetValue(parentId, out var parent) && parent.AiDesignId == item.AiDesignId)
			{
				labels.Add(parent.Label);
				current = parent;
			}
			if (labels.Count == 0) return (DesignParentMenuState.TopLevel, null);
			labels.Reverse();
			return (DesignParentMenuState.HasParent, string.Join(" / ", labels));
		}

		private readonly IRepository mRepository;
	}
}
