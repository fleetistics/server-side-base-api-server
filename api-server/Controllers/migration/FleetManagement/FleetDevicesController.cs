using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.FleetManagement
{
	/// <summary>
	/// Fleet ▸ Fleet Status: the GPS devices of the caller's company (CompanyId claim). Read-only; every user of the company sees every device.
	/// Errors: 404 <c>FleetDeviceNotFound</c> on the single-device read.
	/// </summary>
	public class FleetDevicesController : AuthAPIController
	{
		public FleetDevicesController(IFleetDevicesService fleetDevices)
		{
			mFleetDevices = fleetDevices;
		}

		/// <summary>Active and MobileLogOutInactive devices of the company, with their report dates as stored and their latest diagnostic values.</summary>
		[HttpGet("/api/fleet/devices")]
		[ProducesResponseType(typeof(List<FleetDeviceDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> ListDevices(CancellationToken cancellationToken)
		{
			return Ok(await mFleetDevices.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>One device of the company. 404 <c>FleetDeviceNotFound</c> for an unknown id, a device of another company or one that is not listed.</summary>
		[HttpGet("/api/fleet/devices/{deviceId:int}")]
		[ProducesResponseType(typeof(FleetDeviceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetDevice([FromRoute] int deviceId, CancellationToken cancellationToken)
		{
			var dto = await mFleetDevices.GetAsync(CompanyId, UserId, deviceId, cancellationToken);
			return dto == null ? Fail(StatusCodes.Status404NotFound, "FleetDeviceNotFound", "This device was not found.") : Ok(dto);
		}

		private readonly IFleetDevicesService mFleetDevices;
	}
}
