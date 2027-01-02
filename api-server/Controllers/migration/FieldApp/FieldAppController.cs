using api_server.CompanyMap;
using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FieldApp
{
	/// <summary>
	/// Fleet &gt; Field App Activity: the phones of the company, the open emergency alerts and what the field app has sent; any signed-in user. The
	/// phones follow the company map's access and privacy rules, with its errors.
	/// </summary>
	public class FieldAppController(IFieldAppDeviceService devices, IFieldAppRecordService records) : AuthAPIController
	{
		private const string Route = "/api/field-app";

		[HttpGet(Route + "/devices")]
		[ProducesResponseType(typeof(List<FieldAppDeviceDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFieldAppDevices(CancellationToken cancellationToken)
		{
			var (access, rows) = await devices.ListAsync(UserId, CompanyId, cancellationToken);
			return access == CompanyMapAccess.Allowed ? Ok(rows) : Denied(access);
		}

		[HttpGet(Route + "/devices/{id:int}/track")]
		[ProducesResponseType(typeof(FieldAppTrackDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFieldAppTrack([FromRoute] int id, CancellationToken cancellationToken)
		{
			var (access, track) = await devices.TrackAsync(UserId, CompanyId, id, cancellationToken);
			if (access != CompanyMapAccess.Allowed) return Denied(access);
			return track == null ? Fail(StatusCodes.Status404NotFound, "DeviceNotFound", "That phone is not on the company's map.") : Ok(track);
		}

		[HttpGet(Route + "/alerts")]
		[ProducesResponseType(typeof(List<FieldAppAlertDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFieldAppAlerts(CancellationToken cancellationToken) => Ok(await records.OpenAlertsAsync(CompanyId, UserId, cancellationToken));

		[HttpPost(Route + "/alerts/{id:int}/acknowledge")]
		[ProducesResponseType(typeof(FieldAppAlertDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> AcknowledgeFieldAppAlert([FromRoute] int id, CancellationToken cancellationToken)
		{
			var (outcome, alert) = await records.AcknowledgeAsync(CompanyId, UserId, id, cancellationToken);
			return outcome switch
			{
				FieldAppAcknowledgeOutcome.AlertEnded => Fail(StatusCodes.Status409Conflict, "AlertEnded", "This alert has ended in the meantime."),
				FieldAppAcknowledgeOutcome.Done when alert != null => Ok(alert),
				_ => Fail(StatusCodes.Status404NotFound, "AlertNotFound", "That alert does not exist."),
			};
		}

		/// <summary><c>type</c>: alert or update; anything else is both. <c>status</c>: active, the alerts that are still open.</summary>
		[HttpGet(Route + "/records")]
		[ProducesResponseType(typeof(FieldAppRecordPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFieldAppRecords([FromQuery] string? type, [FromQuery] string? q, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default, [FromQuery] string? status = null)
		{
			if (to < from) return Reversed();
			if (status is not (null or FieldAppRecordQuery.ActiveStatus)) return UnknownStatus();
			return Ok(await records.ListAsync(CompanyId, UserId, new FieldAppRecordQuery(type, q, from, to, status), Math.Clamp(page, 1, 1_000_000), cancellationToken));
		}

		[HttpGet(Route + "/records/export")]
		[ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "text/csv")]
		public async Task<IActionResult> ExportFieldAppRecords([FromQuery] string? type, [FromQuery] string? q, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
			CancellationToken cancellationToken, [FromQuery] string? status = null)
		{
			if (to < from) return Reversed();
			if (status is not (null or FieldAppRecordQuery.ActiveStatus)) return UnknownStatus();
			var content = await records.ExportAsync(CompanyId, UserId, new FieldAppRecordQuery(type, q, from, to, status), cancellationToken);
			return File(content, "text/csv; charset=utf-8", "field-app-records.csv");
		}

		[HttpGet(Route + "/figures")]
		[ProducesResponseType(typeof(FieldAppFiguresDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetFieldAppFigures(CancellationToken cancellationToken) => Ok(await records.FiguresAsync(CompanyId, UserId, cancellationToken));

		private ObjectResult UnknownStatus() => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.",
			new Dictionary<string, string[]> { ["Status"] = ["There is no such status."] });

		private ObjectResult Reversed() => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "The last day is before the first.",
			new Dictionary<string, string[]> { ["To"] = ["The last day is before the first."] });

		private ObjectResult Denied(CompanyMapAccess access) => access == CompanyMapAccess.CompanyUnavailable
			? Fail(StatusCodes.Status410Gone, "CompanyMapGone", "The company map is not available for this company.")
			: Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You may not see this company's map.");
	}
}
