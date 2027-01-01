using api_server.Controllers.Menu.Dto;
using api_server.Controllers.Menu.Services;
using api_server.MapIcons;
using exs.Database.Commons.Interfaces;

namespace api_server.CompanyModules
{
	/// <summary>The menu without the modules the company switched off. Super users keep the full menu. The pages stay: a switched-off module must never close a page.</summary>
	public sealed class ModuleMenuService(MenuService menu, IRepository repository, IMapIconPortalOwner owners, ILogger<ModuleMenuService> logger) : IMenuService
	{
		public async Task<MyMenuDto> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken)
		{
			var full = await menu.GetMyMenuAsync(userId, companyId, cancellationToken);
			if (companyId is not { } company || full.Items.Count == 0 || owners.IsPortalOwner(userId)) return full;
			try
			{
				var off = (await CompanyModuleStates.LatestAsync(repository, company, cancellationToken)).Where(e => !e.IsOn).Select(e => e.ModuleKey).ToHashSet();
				return off.Count == 0 ? full : new MyMenuDto { Items = [.. ModuleMenuFilter.Without(full.Items, ModuleList.All.Where(m => off.Contains(m.Key)))], Pages = full.Pages };
			}
			catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				// Without the switches the menu is whole, not missing.
				logger.LogError(ex, "The module switches of company {CompanyId} could not be read", company);
				return full;
			}
		}
	}
}
