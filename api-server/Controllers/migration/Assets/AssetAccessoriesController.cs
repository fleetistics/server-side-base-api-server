using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Assets
{
	/// <summary>
	/// The company's accessory catalog for the asset form. Any member of the company may read and write; scoped to the CompanyId of the token.
	/// Errors: 400 <c>ValidationFailed</c>; 409 <c>AccessoryCatalogChanged</c> (a concurrent save collided: reload).
	/// </summary>
	public class AssetAccessoriesController : AuthAPIController
	{
		public AssetAccessoriesController(IAssetAccessoriesService accessories)
		{
			mAccessories = accessories;
		}

		/// <summary>The company's catalog, or the defaults until it has saved its own. Writes nothing.</summary>
		[HttpGet("/api/assets/accessories")]
		[ProducesResponseType(typeof(AccessoryCatalogDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAccessories(CancellationToken cancellationToken)
		{
			return Ok(await mAccessories.GetAsync(CompanyId, cancellationToken));
		}

		/// <summary>Replaces the whole catalog (a full replace is meant: the form edits the list). 200 with the new state.</summary>
		[HttpPut("/api/assets/accessories")]
		[ProducesResponseType(typeof(AccessoryCatalogDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PutAccessories([FromBody] AccessoryCatalogPutDto body, CancellationToken cancellationToken)
		{
			var result = await mAccessories.PutAsync(CompanyId, body.Names, cancellationToken);
			return result.Outcome == AccessoryOutcome.Done
				? Ok(result.Value)
				: Fail(StatusCodes.Status409Conflict, "AccessoryCatalogChanged", "Someone else changed the accessory list. Reload it and try again.");
		}

		private readonly IAssetAccessoriesService mAccessories;
	}
}
