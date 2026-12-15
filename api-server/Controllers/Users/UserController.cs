using api_server.Controllers.Base;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Users
{
	// Thin HTTP surface: queries, mapping and rules live in IUserService (UserService).
	public class UserController : AuthAPIController
	{
		public UserController(IUserService users)
		{
			mUsers = users;
		}

		//[HttpGet("/api/users/{userId}")]
		//[ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
		//[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		//public async Task<IActionResult> GetUser([FromRoute] int userId, CancellationToken cancellationToken)
		//{
		//	var user = await mUsers.GetUserAsync(userId, cancellationToken);
		//	if (user == null)
		//	{
		//		return Fail(StatusCodes.Status404NotFound, "UserNotFound", "User not found.");
		//	}
		//	return Ok(user);
		//}

		[HttpGet("/api/users/me")]
		[ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetMyUser(CancellationToken cancellationToken)
		{
			var user = await mUsers.GetEditUserAsync(UserId, cancellationToken);
			if (user == null)
			{
				return Fail(StatusCodes.Status404NotFound, "UserNotFound", "User not found.");
			}
			return Ok(user);
		}

		//[HttpGet("/api/users")]
		//[ProducesResponseType(typeof(IEnumerable<UserDto>), StatusCodes.Status200OK)]
		//public async Task<IActionResult> GetUsers(CancellationToken cancellationToken)
		//{
		//	return Ok(await mUsers.GetActiveUsersAsync(cancellationToken));
		//}

		// Full-replace update is disabled: PatchUser is the only supported way to modify a user.
		[HttpPut("/api/users/{userId}")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status405MethodNotAllowed)]
		public IActionResult UpdateUser()
		{
			return Fail(StatusCodes.Status405MethodNotAllowed, "UsePatch", "Updating a user via PUT is not supported; use PATCH instead.");
		}

		[HttpPatch("/api/users/{userId}")]
		[ProducesResponseType(StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchUser([FromRoute] int userId, [FromBody] UserPatchDto patch, CancellationToken cancellationToken)
		{
			if (!await mUsers.CanPatchUserAsync(UserId, CompanyId, userId, cancellationToken))
			{
				return Fail(StatusCodes.Status403Forbidden, "UserEditNotAllowed", "You can't edit this user.");
			}
			switch (await mUsers.CheckMfaRulesAsync(UserId, userId, patch, cancellationToken))
			{
				case UserPatchMfaProblem.UseProfileFlow:
					return Fail(StatusCodes.Status409Conflict, "mfa_use_profile_flow", "Two-step verification is turned on or off in your own security settings, with a code.");
				case UserPatchMfaProblem.EmailLocked:
					return Fail(StatusCodes.Status409Conflict, "mfa_email_locked", "Turn off two-step verification before changing your email address.");
				case UserPatchMfaProblem.EmailSelfOnly:
					return Fail(StatusCodes.Status403Forbidden, "email_change_self_only", "Only the user can change their own email address.");
			}
			var found = await mUsers.PatchUserAsync(userId, patch, cancellationToken);
			if (!found)
			{
				return Fail(StatusCodes.Status404NotFound, "UserNotFound", "User not found.");
			}
			return Ok();
		}

		[Idempotent]
		[HttpPost("/api/users")]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status405MethodNotAllowed)]
        public IActionResult CreateUser()
        {
            return Fail(StatusCodes.Status405MethodNotAllowed, "UseRegister", "Creating a user via POST is not supported; use Register instead.");
        }

		private readonly IUserService mUsers;
	}
}
