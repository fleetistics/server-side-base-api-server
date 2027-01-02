using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.LockedMenus
{
	/// <summary>The menu items shown as locked on the profile page. Read-only.</summary>
	public class LockedMenuController : AuthAPIController
	{
		public LockedMenuController(ILockedMenuService locked)
		{
			mLocked = locked;
		}

		[HttpGet("/api/menu/my/locked")]
		[ProducesResponseType(typeof(List<LockedMenuItemDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetLocked(CancellationToken cancellationToken) =>
			Ok(await mLocked.ListAsync(UserId, CompanyId, cancellationToken));

		private readonly ILockedMenuService mLocked;
	}
}
