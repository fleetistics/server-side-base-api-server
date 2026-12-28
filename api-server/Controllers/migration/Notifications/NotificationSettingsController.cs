using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Notifications
{
	/// <summary>
	/// Admin &gt; Notifications &gt; Channels: any signed-in user, everything scoped to the token's company. Errors: 400 ValidationFailed with field errors,
	/// 409 SettingsChanged.
	/// </summary>
	public class NotificationSettingsController(INotificationSettingsService settings) : AuthAPIController
	{
		private const string Route = "/api/notification-settings";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(NotificationSettingsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetNotificationSettings(CancellationToken cancellationToken) => Ok(await settings.GetAsync(CompanyId, cancellationToken));

		[HttpPut(Route)]
		[ProducesResponseType(typeof(NotificationSettingsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveNotificationSettings([FromBody] NotificationSettingsSaveDto body, CancellationToken cancellationToken)
		{
			var result = await settings.SaveAsync(CompanyId, UserId, body, PortalAddress.Of(HttpContext), cancellationToken);
			return result.Outcome switch
			{
				NotificationSettingsOutcome.Done => Ok(await settings.GetAsync(CompanyId, cancellationToken)),
				NotificationSettingsOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", result.Errors!),
				_ => Fail(StatusCodes.Status409Conflict, nameof(NotificationSettingsOutcome.SettingsChanged),
					"Somebody else changed these settings. Load them again, then make your changes."),
			};
		}
	}
}
