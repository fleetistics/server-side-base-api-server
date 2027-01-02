using api_server.CompanyModules;
using api_server.Controllers.Menu.Dto;
using api_server.Controllers.Menu.Services;
using api_server.MapIcons;
using db_model.AppStructure;
using db_model.Permissions;
using exs.Database.Commons.Interfaces;

namespace api_server.LockedMenus
{
	public interface ILockedMenuService
	{
		Task<List<LockedMenuItemDto>> ListAsync(int userId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// What the company's menu offers and the caller's role does not: the items the company may have (level, hidden items and switched-off modules taken
	/// out) without those of the caller's own menu. Display only; it grants and denies nothing.
	/// </summary>
	public sealed class LockedMenuService(IRepository repository, IMenuService menu, IMapIconPortalOwner owners, IConfiguration configuration) : ILockedMenuService
	{
		public async Task<List<LockedMenuItemDto>> ListAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			// A super user opens everything.
			if ((configuration.GetSection(MenuService.SuperUserIdsKey).Get<int[]>() ?? []).Contains(userId)) return [];
			var scope = await MenuScope.LoadAsync(repository, companyId, cancellationToken);
			if (scope == null) return [];

			// The whole menu of the company as a tree, hidden items left out; then the switched-off modules, by the rule of the menu itself.
			var items = scope.VisibleItems;
			var all = items.Select(i => new Role2MenuItem { ApplicationMenuItemId = i.Id, CanView = true }).ToList();
			IEnumerable<MenuItemDto> offered = MenuTreeBuilder.Build(items, all, scope.Pages);
			if (!owners.IsPortalOwner(userId))
			{
				var off = (await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken)).Where(e => !e.IsOn).Select(e => e.ModuleKey).ToHashSet();
				if (off.Count > 0) offered = ModuleMenuFilter.Without(offered, ModuleList.All.Where(m => off.Contains(m.Key)));
			}

			var mine = Flatten((await menu.GetMyMenuAsync(userId, companyId, cancellationToken)).Items).Select(i => i.Id).ToHashSet();
			var byId = items.ToDictionary(i => i.Id);
			return Flatten(offered).Where(i => !mine.Contains(i.Id)).Select(i => byId[i.Id])
				.OrderBy(i => i.OrderBy ?? short.MaxValue).ThenBy(i => i.Id)
				.Select(i => new LockedMenuItemDto { Id = i.Id, ParentId = i.ParentId, Title = i.Title, Icon = i.Icon, Order = i.OrderBy })
				.ToList();
		}

		private static IEnumerable<MenuItemDto> Flatten(IEnumerable<MenuItemDto> items) => items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));
	}
}
