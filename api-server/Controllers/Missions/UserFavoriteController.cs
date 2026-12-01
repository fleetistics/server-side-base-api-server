using api_server.Controllers.Base;

using Microsoft.AspNetCore.Mvc;

namespace api_server.Missions
{
	public class UserFavoriteController : AuthAPIController
	{
		public UserFavoriteController(IUserFavoriteService userFavoriteService)
		{
			mUserFavoriteService = userFavoriteService;
		}

		/// <summary>Ids of the users the current user marked as favorite in their current company; empty when they have no active company.</summary>
		[HttpGet("/api/mission/favorite-users")]
		[ProducesResponseType(typeof(List<int>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyFavoriteUserIds(CancellationToken cancellationToken)
		{
			if (CompanyId == null) return Ok(new List<int>());
			var ids = await mUserFavoriteService.GetMyFavoriteUserIdsAsync(UserId, CompanyId.Value, cancellationToken);
			return Ok(ids);
		}

		/// <summary>Adds or removes a user from the current user's favorites in their current company.</summary>
		[HttpPost("/api/mission/favorite-users")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> SetFavoriteUser([FromBody] SetFavoriteUserRequestData request, CancellationToken cancellationToken)
		{
			if (CompanyId == null) return BadRequest(new { message = "No active company." });
			if (request.UserId <= 0) return BadRequest(new { message = "Invalid user id." });
			await mUserFavoriteService.SetFavoriteUserAsync(UserId, CompanyId.Value, request.UserId, request.IsFavorite, cancellationToken);
			return NoContent();
		}

		private readonly IUserFavoriteService mUserFavoriteService;
	}
}
