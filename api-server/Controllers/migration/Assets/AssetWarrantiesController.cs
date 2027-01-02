using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Assets
{
	/// <summary>
	/// The Asset Warranty Status report (Fleet ▸ Reports) of the caller's company. Any member of the company may read; every query is scoped to the CompanyId of the token. A warranty's status is computed on every
	/// read (never stored, no job): the asset's current meters (the linked GPS device's reading, else the last manual one) against the warranty's date, distance and engine-hours limits, as of the company's today.
	/// Warranties are written with the asset (POST / PATCH /api/assets), not here.
	/// </summary>
	public class AssetWarrantiesController : AuthAPIController
	{
		public AssetWarrantiesController(IAssetWarrantiesService warranties)
		{
			mWarranties = warranties;
		}

		/// <summary>
		/// The company's non-Sold assets: one row per warranty and one "no coverage" row per asset without any, with the asset's branch, its current meters and where each came from, and the computed status.
		/// Filters and KPIs are computed in the portal from these rows.
		/// </summary>
		[HttpGet("/api/assets/warranty-report")]
		[ProducesResponseType(typeof(AssetWarrantyReportDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetReport([FromQuery] int? orgUnitId, [FromServices] api_server.OrgAccess.IOrgAccessService access, CancellationToken cancellationToken)
		{
			if (orgUnitId is { } unit && !await access.NarrowAsync(CompanyId, UserId, unit, cancellationToken))
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the marked fields.", new Dictionary<string, string[]> { ["OrgUnitId"] = ["Choose a level you have access to."] });
			return Ok(await mWarranties.ReportAsync(CompanyId, UserId, cancellationToken));
		}

		private readonly IAssetWarrantiesService mWarranties;
	}
}
