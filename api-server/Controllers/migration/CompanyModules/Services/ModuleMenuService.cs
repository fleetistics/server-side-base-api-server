using api_server.Controllers.Menu.Dto;
using api_server.Controllers.Menu.Services;
using api_server.MapIcons;

namespace api_server.CompanyModules
{
	/// <summary>The menu without the modules the company switched off or does not have. Super users keep the full menu. The pages stay: a switched-off module must never close a page.</summary>
	public sealed class ModuleMenuService(MenuService menu, IServiceAccess services, IMapIconPortalOwner owners) : IMenuService
	{
		public async Task<MyMenuDto> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken)
		{
			var full = await menu.GetMyMenuAsync(userId, companyId, cancellationToken);
			if (companyId is not { } company || full.Items.Count == 0 || owners.IsPortalOwner(userId)) return full;
			var off = await services.HiddenAsync(company, cancellationToken);
			return off.Count == 0 ? full : new MyMenuDto { Items = [.. ModuleMenuFilter.Without(full.Items, ModuleList.All.Where(m => off.Contains(m.Key)))], Pages = full.Pages };
		}
	}
}
