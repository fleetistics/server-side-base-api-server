using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyModules
{
	/// <summary>
	/// Prices, packages and the services of accounts, for the operator (SiteOwner). Errors: 400 ValidationFailed; 403 NotSiteOwner; 404 ModuleNotFound, PackageNotFound,
	/// AccountNotFound; 409 Changed, CompaniesChanged (errors.Companies holds the new number).
	/// </summary>
	public class ServiceAdminController(IServiceAdminService admin) : AuthAPIController
	{
		private const string Offers = "/api/service-offers";
		private const string Packages = "/api/service-packages";
		private const string Accounts = "/api/service-accounts";

		private ServiceCaller Caller => new(UserId, CompanyId, SessionId);

		[HttpGet(Offers)]
		[ProducesResponseType(typeof(ServiceOffersDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetServiceOffers(CancellationToken cancellationToken) => Answer(await admin.OffersAsync(CompanyId, cancellationToken));

		[HttpGet(Offers + "/{key}/pricing-preview")]
		[ProducesResponseType(typeof(ServicePricingPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetServicePricingPreview([FromRoute] string key, [FromQuery] int productId, CancellationToken cancellationToken) =>
			Answer(await admin.PricingPreviewAsync(CompanyId, key, productId, cancellationToken));

		[HttpPut(Offers + "/{key}")]
		[ProducesResponseType(typeof(ServiceOffersDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutServiceOffer([FromRoute] string key, [FromBody] ServiceOfferSaveDto body, CancellationToken cancellationToken) =>
			Answer(await admin.SaveOfferAsync(Caller, key, body, cancellationToken));

		[HttpGet(Packages)]
		[ProducesResponseType(typeof(ServicePackagesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetServicePackages(CancellationToken cancellationToken) => Answer(await admin.PackagesAsync(CompanyId, cancellationToken));

		[HttpPost(Packages)]
		[ProducesResponseType(typeof(ServicePackagesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> PostServicePackage([FromBody] ServicePackageSaveDto body, CancellationToken cancellationToken) =>
			Answer(await admin.SavePackageAsync(Caller, null, body, cancellationToken));

		[HttpPut(Packages + "/{id:int}")]
		[ProducesResponseType(typeof(ServicePackagesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutServicePackage([FromRoute] int id, [FromBody] ServicePackageSaveDto body, CancellationToken cancellationToken) =>
			Answer(await admin.SavePackageAsync(Caller, id, body, cancellationToken));

		[HttpGet(Accounts)]
		[ProducesResponseType(typeof(List<AccountPlanDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetAccountPlans(CancellationToken cancellationToken) => Answer(await admin.PlansAsync(CompanyId, cancellationToken));

		[HttpGet(Accounts + "/{companyId:int}")]
		[ProducesResponseType(typeof(AccountServicesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAccountServices([FromRoute] int companyId, CancellationToken cancellationToken) =>
			Answer(await admin.AccountAsync(CompanyId, companyId, cancellationToken));

		[HttpGet(Accounts + "/{companyId:int}/package-preview")]
		[ProducesResponseType(typeof(PackagePreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAccountPackagePreview([FromRoute] int companyId, [FromQuery] int? packageId, CancellationToken cancellationToken) =>
			Answer(await admin.PackagePreviewAsync(CompanyId, companyId, packageId, cancellationToken));

		[HttpPut(Accounts + "/{companyId:int}/package")]
		[ProducesResponseType(typeof(AccountServicesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutAccountPackage([FromRoute] int companyId, [FromBody] AccountPackageSaveDto body, CancellationToken cancellationToken) =>
			Answer(await admin.SetPackageAsync(Caller, companyId, body, cancellationToken));

		[HttpPut(Accounts + "/{companyId:int}/no-charge/{key}")]
		[ProducesResponseType(typeof(AccountServicesDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutAccountNoCharge([FromRoute] int companyId, [FromRoute] string key, [FromBody] AccountNoChargeDto body, CancellationToken cancellationToken) =>
			Answer(await admin.SetNoChargeAsync(Caller, companyId, key, body, cancellationToken));

		private IActionResult Answer<T>(ServiceAdminResult<T> result) => result.Outcome switch
		{
			ServiceAdminOutcome.Done => Ok(result.Value),
			ServiceAdminOutcome.Invalid => FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the highlighted fields.", result.Errors!),
			ServiceAdminOutcome.NotSiteOwner => Fail(StatusCodes.Status403Forbidden, nameof(ServiceAdminOutcome.NotSiteOwner), "Only the operator can manage services and packages."),
			ServiceAdminOutcome.ModuleNotFound => Fail(StatusCodes.Status404NotFound, nameof(ServiceAdminOutcome.ModuleNotFound), "There is no such service."),
			ServiceAdminOutcome.PackageNotFound => Fail(StatusCodes.Status404NotFound, nameof(ServiceAdminOutcome.PackageNotFound), "That package is not available."),
			ServiceAdminOutcome.AccountNotFound => Fail(StatusCodes.Status404NotFound, nameof(ServiceAdminOutcome.AccountNotFound), "That company is not in your account list."),
			ServiceAdminOutcome.Changed => Fail(StatusCodes.Status409Conflict, nameof(ServiceAdminOutcome.Changed), "Someone else changed this. Reload and try again."),
			ServiceAdminOutcome.CompaniesChanged => FailFields(StatusCodes.Status409Conflict, nameof(ServiceAdminOutcome.CompaniesChanged), "The number of companies changed. Check it and confirm again.", result.Errors!),
			_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
		};
	}
}
