using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Technicians: the roster, the profiles, the reports and the free times of the order window. Any member of the company; every query is scoped to the
	/// CompanyId of the token. Errors: 400 <c>ValidationFailed</c> (on the field); 404 <c>TechnicianNotFound</c>; 409 <c>TechnicianChanged</c>.
	/// </summary>
	public class TechniciansController : AuthAPIController
	{
		public TechniciansController(ITechniciansService technicians, ITechnicianReportsService reports, ITechnicianScheduleService schedule)
		{
			mTechnicians = technicians;
			mReports = reports;
			mSchedule = schedule;
		}

		/// <summary>Every technician, by name. Without the hourly rate.</summary>
		[HttpGet("/api/fleet/technicians")]
		[ProducesResponseType(typeof(TechnicianListDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetTechnicians(CancellationToken cancellationToken) => Ok(await mTechnicians.ListAsync(CompanyId, UserId, cancellationToken));

		/// <summary>One technician for the window, with the hourly rate.</summary>
		[HttpGet("/api/fleet/technicians/{userId:int}")]
		[ProducesResponseType(typeof(TechnicianDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetTechnician([FromRoute] int userId, CancellationToken cancellationToken)
		{
			var value = await mTechnicians.GetAsync(CompanyId, UserId, userId, cancellationToken);
			return value != null ? Ok(value) : NotATechnician();
		}

		[HttpPut("/api/fleet/technicians/{userId:int}")]
		[ProducesResponseType(typeof(TechnicianDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveTechnician([FromRoute] int userId, [FromBody] TechnicianSaveDto body, CancellationToken cancellationToken)
		{
			var result = await mTechnicians.SaveAsync(CompanyId, UserId, userId, body, cancellationToken);
			return result.Outcome switch
			{
				TechnicianOutcome.Done => Ok(result.Value),
				TechnicianOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", result.Errors!),
				TechnicianOutcome.Changed => Fail(StatusCodes.Status409Conflict, "TechnicianChanged", "Someone else changed this technician. Load the latest version."),
				_ => NotATechnician(),
			};
		}

		[HttpGet("/api/fleet/technicians/reports/productivity")]
		[ProducesResponseType(typeof(ProductivityReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetProductivity([FromQuery] string? period, CancellationToken cancellationToken) =>
			await mReports.ProductivityAsync(CompanyId, UserId, period, cancellationToken) is { } value ? Ok(value) : NoSuchPeriod();

		[HttpGet("/api/fleet/technicians/reports/cost-of-ownership")]
		[ProducesResponseType(typeof(OwnershipReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCostOfOwnership(CancellationToken cancellationToken) => Ok(await mReports.OwnershipAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/fleet/technicians/reports/out-of-service")]
		[ProducesResponseType(typeof(OutOfServiceReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOutOfService(CancellationToken cancellationToken) => Ok(await mReports.OutOfServiceAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/fleet/technicians/reports/repair-summary")]
		[ProducesResponseType(typeof(RepairSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetRepairSummary([FromQuery] string? period, CancellationToken cancellationToken) =>
			await mReports.RepairSummaryAsync(CompanyId, UserId, period, cancellationToken) is { } value ? Ok(value) : NoSuchPeriod();

		[HttpGet("/api/fleet/technicians/reports/maintenance-status")]
		[ProducesResponseType(typeof(MaintenanceStatusDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMaintenanceStatus([FromQuery] string? period, CancellationToken cancellationToken) =>
			await mReports.MaintenanceStatusAsync(CompanyId, UserId, period, cancellationToken) is { } value ? Ok(value) : NoSuchPeriod();

		/// <summary>One page of the open orders. Sort: days (default, longest first), number, asset, title, technician, status, priority. Assignee 0 is Unassigned.</summary>
		[HttpGet("/api/fleet/technicians/open-orders")]
		[ProducesResponseType(typeof(OpenOrderPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOpenOrders([FromQuery] string? search, [FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] int? assigneeUserId,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await mReports.OpenOrdersAsync(CompanyId, UserId, new OpenOrderQuery(search, sort, descending, assigneeUserId), page, cancellationToken));

		/// <summary>All open orders matching the same filters and sort.</summary>
		[HttpGet("/api/fleet/technicians/open-orders/export")]
		[ProducesResponseType(typeof(OpenOrderPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> ExportOpenOrders([FromQuery] string? search, [FromQuery] string? sort, [FromQuery] bool descending, [FromQuery] int? assigneeUserId,
			CancellationToken cancellationToken) =>
			Ok(await mReports.OpenOrdersAsync(CompanyId, UserId, new OpenOrderQuery(search, sort, descending, assigneeUserId), null, cancellationToken));

		/// <summary>The technicians qualified for a category, each with free times. <paramref name="orderId"/> is the order being edited.</summary>
		[HttpGet("/api/fleet/technicians/schedule")]
		[ProducesResponseType(typeof(ScheduleDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetSchedule([FromQuery] short? categoryId, [FromQuery] int? orderId, CancellationToken cancellationToken) =>
			Ok(await mSchedule.GetAsync(CompanyId, UserId, categoryId, orderId, cancellationToken));

		private ObjectResult NotATechnician() => Fail(StatusCodes.Status404NotFound, "TechnicianNotFound", "This person is not a technician of your company.");

		private ObjectResult NoSuchPeriod() => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Choose a period.",
			new Dictionary<string, string[]> { ["Period"] = ["Choose a period."] });

		private readonly ITechniciansService mTechnicians;
		private readonly ITechnicianReportsService mReports;
		private readonly ITechnicianScheduleService mSchedule;
	}
}
