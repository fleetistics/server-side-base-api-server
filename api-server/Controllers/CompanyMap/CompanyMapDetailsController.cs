using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyMap
{
	/// <summary>Details behind a click on the company map, loaded when the side panel opens (see companyMapContext_spec.md).</summary>
	public class CompanyMapDetailsController : AuthAPIController
	{
		public CompanyMapDetailsController(ICompanyMapDetailsService service)
		{
			mService = service;
		}

		/// <summary>
		/// A fleet device of the caller's company or the phone of one of its users. 404 for anything else, 403 when the caller is
		/// not an active user of the company, 410 when the company is not an active Account company. A device hidden by location
		/// privacy comes back with its identity only.
		/// </summary>
		[HttpGet("/api/company/map-context/devices/{deviceId:int}")]
		[ProducesResponseType(typeof(CompanyMapDeviceDetailsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetDevice(int deviceId, CancellationToken cancellationToken)
		{
			var result = await mService.GetDeviceAsync(UserId, CompanyId, deviceId, cancellationToken);
			return toActionResult(result);
		}

		/// <summary>
		/// The details of up to 50 devices at once, for the cards on screen in the map's side list. Ids that are not on the caller's
		/// map are left out of the answer. 400 for an empty list or more than 50 ids; otherwise the same errors as the device endpoint.
		/// </summary>
		[HttpPost("/api/company/map-context/devices/details")]
		[ProducesResponseType(typeof(List<CompanyMapDeviceDetailsDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetDevices([FromBody] CompanyMapDevicesDetailsRequest request, CancellationToken cancellationToken)
		{
			if (request.Ids == null || request.Ids.Count == 0 || request.Ids.Count > ICompanyMapDetailsService.MaxBatch)
			{
				return Fail(StatusCodes.Status400BadRequest, "CompanyMapBadBatch", $"Send between 1 and {ICompanyMapDetailsService.MaxBatch} device ids.");
			}
			var result = await mService.GetDevicesAsync(UserId, CompanyId, request.Ids, cancellationToken);
			return toActionResult(result);
		}

		/// <summary>An active user of the caller's company, with the phone and email. Same errors as the device endpoint.</summary>
		[HttpGet("/api/company/map-context/users/{userId:int}")]
		[ProducesResponseType(typeof(CompanyMapUserDetailsDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetUser(int userId, CancellationToken cancellationToken)
		{
			var result = await mService.GetUserAsync(UserId, CompanyId, userId, cancellationToken);
			return toActionResult(result);
		}

		private IActionResult toActionResult<T>(CompanyMapDetailsResult<T> result) where T : class => result.Outcome switch
		{
			CompanyMapDetailsOutcome.CompanyUnavailable => Fail(StatusCodes.Status410Gone, "CompanyMapGone", "The company map is not available for this company."),
			CompanyMapDetailsOutcome.Forbidden => Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You may not see this company's map."),
			CompanyMapDetailsOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "CompanyMapItemNotFound", "This item is not on the company map."),
			_ => Ok(result.Value)
		};

		private readonly ICompanyMapDetailsService mService;
	}
}
