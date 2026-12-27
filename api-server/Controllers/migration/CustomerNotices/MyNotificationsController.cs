using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CustomerNotices
{
	/// <summary>
	/// The notifications of the signed-in person in the company of the session; there is no role check. What belongs to someone else does not exist: 404
	/// <c>NotificationNotFound</c>. Repeats change nothing.
	/// </summary>
	public class MyNotificationsController : AuthAPIController
	{
		public MyNotificationsController(IMyNotificationsService notifications)
		{
			mNotifications = notifications;
		}

		/// <summary>The unread count and the windows to show. The only call the portal repeats.</summary>
		[HttpGet("/api/my-notifications/status")]
		[ProducesResponseType(typeof(MyNotificationStatusDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyNotificationStatus(CancellationToken cancellationToken) =>
			Ok(await mNotifications.StatusAsync(CompanyId, UserId, cancellationToken));

		/// <summary>Twenty entries of the bell, the newest first.</summary>
		[HttpGet("/api/my-notifications")]
		[ProducesResponseType(typeof(MyNotificationPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMyNotifications([FromQuery] int? before, CancellationToken cancellationToken) =>
			Ok(await mNotifications.ListAsync(CompanyId, UserId, before, cancellationToken));

		[HttpPatch("/api/my-notifications/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SetMyNotificationRead([FromRoute] int id, [FromBody] MyNotificationPatchDto body, CancellationToken cancellationToken) =>
			await mNotifications.SetReadAsync(CompanyId, UserId, id, body.IsRead, cancellationToken) ? NoContent() : NotMine();

		[HttpPost("/api/my-notifications/read-all")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		public async Task<IActionResult> ReadAllMyNotifications([FromBody] MyNotificationReadAllDto body, CancellationToken cancellationToken)
		{
			await mNotifications.ReadAllAsync(CompanyId, UserId, body.UpToId, cancellationToken);
			return NoContent();
		}

		[HttpPost("/api/my-notifications/{id:int}/dismiss")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DismissMyNotification([FromRoute] int id, CancellationToken cancellationToken) =>
			await mNotifications.DismissAsync(CompanyId, UserId, id, cancellationToken) ? NoContent() : NotMine();

		private ObjectResult NotMine() => Fail(StatusCodes.Status404NotFound, "NotificationNotFound", "There is no such notification.");

		private readonly IMyNotificationsService mNotifications;
	}
}
