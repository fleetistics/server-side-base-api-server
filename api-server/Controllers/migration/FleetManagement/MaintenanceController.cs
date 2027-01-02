using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>Fleet ▸ Maintenance: dashboard figures, asset list and report of the caller's company. Read only.</summary>
	public class MaintenanceController : AuthAPIController
	{
		public MaintenanceController(IMaintenanceService maintenance)
		{
			mMaintenance = maintenance;
		}

		[HttpGet("/api/fleet/maintenance/dashboard")]
		[ProducesResponseType(typeof(MaintenanceDashboardDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMaintenanceDashboard(CancellationToken cancellationToken)
		{
			return Ok(await mMaintenance.DashboardAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>The assets that are not Sold, with their current readings.</summary>
		[HttpGet("/api/fleet/maintenance/assets")]
		[ProducesResponseType(typeof(MaintenanceAssetsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMaintenanceAssets(CancellationToken cancellationToken)
		{
			return Ok(await mMaintenance.AssetsAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>Repair time, time between failures, downtime and cost per distance of the last 30 days and the 30 before, with twelve months of repair time.</summary>
		[HttpGet("/api/fleet/maintenance/report")]
		[ProducesResponseType(typeof(MaintenanceReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetMaintenanceReport(CancellationToken cancellationToken)
		{
			return Ok(await mMaintenance.ReportAsync(CompanyId, UserId, cancellationToken));
		}

		private readonly IMaintenanceService mMaintenance;
	}
}
