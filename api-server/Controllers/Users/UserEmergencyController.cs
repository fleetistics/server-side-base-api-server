using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Users
{
	public class UserEmergencyController : AuthAPIController
	{
		public UserEmergencyController(IUserEmergencyAlertService userEmergencyAlert)
		{
			mUserEmergencyAlert = userEmergencyAlert;
		}

		[HttpPost("/api/users/me/emergency-alert")]
		[ProducesResponseType(typeof(UserEmergencyAlertDto), StatusCodes.Status201Created)]
		public async Task<IActionResult> CreateMyEmergencyAlert([FromBody] CreateUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			var alert = await mUserEmergencyAlert.CreateMyEmergencyAlertAsync(UserId, CompanyId, MobileGpsDeviceId, body, cancellationToken);
			return CreatedAtAction(nameof(GetMyActiveEmergencyAlert), null, alert);
		}

		[HttpGet("/api/users/me/active-emergency-alert")]
		[ProducesResponseType(typeof(MyUserEmergencyAlertDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetMyActiveEmergencyAlert(CancellationToken cancellationToken)
		{
			var alert = await mUserEmergencyAlert.GetMyActiveEmergencyAlertAsync(UserId, cancellationToken);
			if (alert == null)
			{
				return Fail(StatusCodes.Status404NotFound, "NoActiveEmergencyAlert", "No active emergency alert.");
			}
			return Ok(alert);
		}

		[HttpPost("/api/users/me/emergency-alert/complete")]
		[ProducesResponseType(typeof(UserEmergencyAlertDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CompleteMyEmergencyAlert([FromBody] CompleteUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			var alert = await mUserEmergencyAlert.CompleteMyEmergencyAlertAsync(UserId, body, cancellationToken);
			if (alert == null)
			{
				return Fail(StatusCodes.Status404NotFound, "NoActiveEmergencyAlert", "No active emergency alert.");
			}
			return Ok(alert);
		}

		[HttpPost("/api/users/{userId:int}/emergency-alert")]
		[ProducesResponseType(typeof(UserEmergencyAlertDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CreateUserEmergencyAlert(int userId, [FromBody] CreateUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			var alert = await mUserEmergencyAlert.CreateUserEmergencyAlertAsync(userId, CompanyId, body, cancellationToken);
			if (alert == null)
			{
				return Fail(StatusCodes.Status404NotFound, "UserNotFound", "User not found.");
			}
			return StatusCode(StatusCodes.Status201Created, alert);
		}

		[HttpPost("/api/users/{userId:int}/emergency-alert/complete")]
		[ProducesResponseType(typeof(UserEmergencyAlertDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> CompleteUserEmergencyAlert(int userId, [FromBody] CompleteUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			var alert = await mUserEmergencyAlert.CompleteUserEmergencyAlertAsync(userId, CompanyId, body, cancellationToken);
			if (alert == null)
			{
				return Fail(StatusCodes.Status404NotFound, "NoActiveEmergencyAlert", "No active emergency alert.");
			}
			return Ok(alert);
		}

		private readonly IUserEmergencyAlertService mUserEmergencyAlert;
	}
}
