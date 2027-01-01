using api_server.Controllers.Base;
using api_server.Controllers.Menu.Dto;
using api_server.Controllers.Menu.Services;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.Menu
{
	/// <summary>The portal's menu, as the signed-in user's role may see it. Read-only.</summary>
	public class MenuController : AuthAPIController
	{
		public MenuController(IMenuService menu)
		{
			mMenu = menu;
		}

		/// <summary>
		/// What the caller's role may use in their current company (CompanyId claim): the menu, in display order, and every page it may open.
		/// An empty menu, not an error, when there is no current company or the role may view nothing.
		/// Not a security measure: the data endpoints are not restricted by this.
		/// </summary>
		[HttpGet("/api/menu/my")]
		[ProducesResponseType(typeof(MyMenuDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyMenu(CancellationToken cancellationToken) =>
			Ok(await mMenu.GetMyMenuAsync(UserId, CompanyId, cancellationToken));

		private readonly IMenuService mMenu;
	}
}
