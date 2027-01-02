using api_server.CompanyModules;
using api_server.Controllers.Menu.Services;
using api_server.MapIcons;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.RoleGuards
{
	public interface IMenuPreviewService
	{
		/// <summary>Null when the company cannot use the role.</summary>
		Task<MenuPreviewDto?> GetAsync(int userId, int companyId, int roleId, CancellationToken cancellationToken);
	}

	/// <summary>The menu a role of the company sees, built as the own menu is. Display only; it grants and denies nothing.</summary>
	public sealed class MenuPreviewService(IRepository repository, IMapIconPortalOwner owners) : IMenuPreviewService
	{
		public async Task<MenuPreviewDto?> GetAsync(int userId, int companyId, int roleId, CancellationToken cancellationToken)
		{
			var role = await repository.GetQueryable<PermissionRole>(r => r.Id == roleId && (r.CompanyId == null || r.CompanyId == companyId))
				.AsNoTracking().Select(r => r.Name).FirstOrDefaultAsync(cancellationToken);
			if (role == null) return null;

			var preview = new MenuPreviewDto { RoleId = roleId, RoleName = role, Items = [] };
			var scope = await MenuScope.LoadAsync(repository, companyId, cancellationToken);
			if (scope == null) return preview;

			var rights = await scope.LoadRightsAsync(repository, companyId, roleId, cancellationToken);
			var grants = scope.Effective(rights, companyId).Where(g => g.CanView == true).ToList();
			if (grants.Count == 0) return preview;

			var items = MenuTreeBuilder.Build(scope.VisibleItems, grants, scope.Pages).AsEnumerable();
			if (!owners.IsPortalOwner(userId))
			{
				var off = (await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken)).Where(e => !e.IsOn).Select(e => e.ModuleKey).ToHashSet();
				if (off.Count > 0) items = ModuleMenuFilter.Without(items, ModuleList.All.Where(m => off.Contains(m.Key)));
			}
			preview.Items = items.ToList();
			return preview;
		}
	}
}
