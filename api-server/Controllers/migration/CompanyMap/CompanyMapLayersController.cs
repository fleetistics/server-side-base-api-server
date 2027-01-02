using api_server.Controllers.Base;
using exs.Geocoding;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyMap
{
	/// <summary>Reads for the layers and filters of the company map. Nothing is written.</summary>
	public class CompanyMapLayersController : AuthAPIController
	{
		public CompanyMapLayersController(ICompanyMapFuelService fuel, ICompanyMapCustomerService customers, GeocodingOptions geocoding)
		{
			mFuel = fuel;
			mCustomers = customers;
			mGeocoding = geocoding;
		}

		[HttpGet("/api/company/map/fuel")]
		[ProducesResponseType(typeof(List<MapFuelDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
		public async Task<IActionResult> GetFuel(CancellationToken cancellationToken)
		{
			var (access, items) = await mFuel.ListAsync(UserId, CompanyId, cancellationToken);
			return access switch
			{
				CompanyMapAccess.Allowed => Ok(items),
				CompanyMapAccess.CompanyUnavailable => Fail(StatusCodes.Status410Gone, "CompanyMapGone", "The company map is not available for this company."),
				_ => Fail(StatusCodes.Status403Forbidden, "CompanyMapForbidden", "You may not see this company's map."),
			};
		}

		[HttpGet("/api/company/map/customer-locations")]
		[ProducesResponseType(typeof(MapCustomerLocationsDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCustomerLocations(CancellationToken cancellationToken) =>
			Ok(await mCustomers.ListAsync(CompanyId, UserId, cancellationToken));

		[HttpPost("/api/company/map/customer-locations/locate")]
		[ProducesResponseType(typeof(MapLocateDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> Locate([FromBody] MapLocateRequestDto request, CancellationToken cancellationToken)
		{
			if (!mGeocoding.Enabled) return Fail(StatusCodes.Status404NotFound, "NotFound", "Address lookup is not available.");
			if (request.LocationIds.Count > CompanyMapCustomerService.MaxLocate)
				return Fail(StatusCodes.Status400BadRequest, "ValidationFailed", $"At most {CompanyMapCustomerService.MaxLocate} addresses at a time.");
			return Ok(await mCustomers.LocateAsync(CompanyId, UserId, request.LocationIds, cancellationToken));
		}

		private readonly ICompanyMapFuelService mFuel;
		private readonly ICompanyMapCustomerService mCustomers;
		private readonly GeocodingOptions mGeocoding;
	}
}
