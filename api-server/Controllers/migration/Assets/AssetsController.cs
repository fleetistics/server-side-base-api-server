using api_server.Controllers.Base;
using api_server.FleetManagement;
using db_model.FleetManagement;
using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Assets
{
	/// <summary>
	/// The asset registry (Fleet ▸ Administration) of the caller's company. Any member of the company may read and write; every query is scoped to the CompanyId of the token, and who
	/// sees the page is decided by the menu rights. An asset is never deleted: it leaves through the status Sold.
	/// Errors: 404 <c>AssetNotFound</c>; 400 <c>ValidationFailed</c> (fields in errors), <c>GpsDeviceNotFound</c> (errors.GpsDeviceId), <c>OrgUnitNotFound</c> / <c>OrgUnitNotBranch</c> /
	/// <c>OrgUnitInactive</c> (errors.OrgUnitId), <c>FleetGroupNotFound</c> (errors.FleetGroupId), <c>UserNotMember</c> (errors.DriverUserId), <c>WarrantyNotFound</c> (errors["Warranties[i].Id"]: a warranty id that is not one of this asset's, any id on create); warranty field errors are <c>ValidationFailed</c> keyed <c>Warranties[i].Field</c>; 409 <c>AssetCodeTaken</c> (errors.AssetCode), <c>GpsDeviceTaken</c> (errors.GpsDeviceId), <c>AssetChanged</c>, <c>AssetOnLoan</c> (errors.OrgUnitId: an asset on loan keeps its branch until the loan is returned).
	/// </summary>
	public class AssetsController : AuthAPIController
	{
		public AssetsController(IAssetsService assets, IAssetPhotosService photos)
		{
			mAssets = assets;
			mPhotos = photos;
		}

		/// <summary>The request body is the picture itself; it replaces the asset's photo. 400 <c>FileRejected</c>; 404 <c>AssetNotFound</c>.</summary>
		[HttpPut("/api/assets/{assetId:int}/photo")]
		[RequestSizeLimit(IncidentLimits.PictureOrPdfBytes + 1024 * 1024)]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SetAssetPhoto([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			var result = await mPhotos.SetAsync(CompanyId, UserId, assetId, Request.Body, Request.ContentLength, cancellationToken);
			return result.Outcome == AssetPhotoOutcome.Done ? NoContent() : PhotoFailure(result.Outcome);
		}

		/// <summary>404 <c>AssetNotFound</c> (also another company's asset) or <c>PhotoNotFound</c>.</summary>
		[HttpGet("/api/assets/{assetId:int}/photo")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream")]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAssetPhoto([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			var result = await mPhotos.OpenAsync(CompanyId, UserId, assetId, cancellationToken);
			if (result.Outcome != AssetPhotoOutcome.Done) return PhotoFailure(result.Outcome);
			Response.Headers.CacheControl = "private, no-store";
			Response.Headers.XContentTypeOptions = "nosniff";
			return File(result.Content!, "image/jpeg");
		}

		[HttpDelete("/api/assets/{assetId:int}/photo")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> RemoveAssetPhoto([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			var result = await mPhotos.RemoveAsync(CompanyId, UserId, assetId, cancellationToken);
			return result.Outcome == AssetPhotoOutcome.Done ? NoContent() : PhotoFailure(result.Outcome);
		}

		private ObjectResult PhotoFailure(AssetPhotoOutcome outcome)
		{
			const string rejected = "Choose a JPEG, PNG or WebP picture that is not too large.";
			return outcome switch
			{
				AssetPhotoOutcome.AssetNotFound => Fail(StatusCodes.Status404NotFound, "AssetNotFound", "There is no such asset."),
				AssetPhotoOutcome.PhotoNotFound => Fail(StatusCodes.Status404NotFound, "PhotoNotFound", "This asset has no photo."),
				AssetPhotoOutcome.FileRejected => FailFields(StatusCodes.Status400BadRequest, "FileRejected", rejected, new Dictionary<string, string[]> { ["File"] = [rejected] }),
				AssetPhotoOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, "FileStorageUnavailable", "Files are not available right now."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		/// <summary>Every asset of the company, newest first, Sold included.</summary>
		[HttpGet("/api/assets")]
		[ProducesResponseType(typeof(List<AssetListDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAssets(CancellationToken cancellationToken)
		{
			return Ok(await mAssets.ListAsync(CompanyId, UserId, cancellationToken));
		}

		/// <summary>The full record with its accessories. 404 <c>AssetNotFound</c> for an unknown id or another company's asset.</summary>
		[HttpGet("/api/assets/{assetId:int}")]
		[ProducesResponseType(typeof(AssetDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAsset([FromRoute] int assetId, CancellationToken cancellationToken)
		{
			var dto = await mAssets.GetAsync(CompanyId, UserId, assetId, cancellationToken);
			return dto == null ? Failure(AssetOutcome.NotFound, null) : Ok(dto);
		}

		/// <summary>Creates an asset. A repeated request (the shared retry of 5xx) answers 409 AssetCodeTaken; the list refresh then shows the asset.</summary>
		[HttpPost("/api/assets")]
		[ProducesResponseType(typeof(AssetDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateAsset([FromBody] AssetCreateDto body, CancellationToken cancellationToken)
		{
			var result = await mAssets.CreateAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == AssetOutcome.Done ? Created($"/api/assets/{result.Value!.Id}", result.Value) : Failure(result.Outcome, result.Message, result.Field);
		}

		/// <summary>Changes the fields that are sent. 200 with the new state.</summary>
		[HttpPatch("/api/assets/{assetId:int}")]
		[ProducesResponseType(typeof(AssetDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> PatchAsset([FromRoute] int assetId, [FromBody] AssetPatchDto body, CancellationToken cancellationToken)
		{
			var result = await mAssets.PatchAsync(CompanyId, UserId, assetId, body, cancellationToken);
			return result.Outcome == AssetOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message, result.Field);
		}

		/// <summary>Adds the good rows of a CSV file and names the others. Needs an Idempotency-Key.</summary>
		[HttpPost("/api/assets/import")]
		[Idempotent]
		[RequestSizeLimit(2 * 1024 * 1024)]
		[ProducesResponseType(typeof(AssetImportResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ImportAssets([FromBody] AssetImportDto body, CancellationToken cancellationToken)
		{
			var result = await mAssets.ImportAsync(CompanyId, UserId, body, cancellationToken);
			return result.Outcome == AssetOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Message, result.Field);
		}

		private ObjectResult Failure(AssetOutcome outcome, string? message, string? field = null)
		{
			ObjectResult Field(int status, string field, string text) =>
				FailFields(status, outcome.ToString(), message ?? text, new Dictionary<string, string[]> { [field] = [message ?? text] });
			return outcome switch
			{
				AssetOutcome.NotFound => Fail(StatusCodes.Status404NotFound, "AssetNotFound", message ?? "There is no such asset."),
				AssetOutcome.GpsDeviceNotFound => Field(StatusCodes.Status400BadRequest, "GpsDeviceId", "That GPS device is not available for this company."),
				AssetOutcome.OnLoan => FailFields(StatusCodes.Status409Conflict, "AssetOnLoan", message ?? "This asset is on loan. Return it before changing its branch.",
					new Dictionary<string, string[]> { ["OrgUnitId"] = [message ?? "This asset is on loan. Return it before changing its branch."] }),
				AssetOutcome.GpsDeviceTaken => Field(StatusCodes.Status409Conflict, "GpsDeviceId", "Another asset already uses that GPS device."),
				AssetOutcome.OrgUnitNotFound => Field(StatusCodes.Status400BadRequest, "OrgUnitId", "That branch does not exist."),
				AssetOutcome.OrgUnitNotBranch => Field(StatusCodes.Status400BadRequest, "OrgUnitId", "Choose a branch, not a division or region."),
				AssetOutcome.OrgUnitInactive => Field(StatusCodes.Status400BadRequest, "OrgUnitId", "That branch is inactive."),
				AssetOutcome.FleetGroupNotFound => Field(StatusCodes.Status400BadRequest, "FleetGroupId", "That group does not exist."),
				AssetOutcome.WarrantyNotFound => FailFields(StatusCodes.Status400BadRequest, "WarrantyNotFound", message ?? "That warranty is not one of this asset's warranties.",
					new Dictionary<string, string[]> { [field ?? "Warranties"] = [message ?? "That warranty is not one of this asset's warranties."] }),
				AssetOutcome.UserNotMember => Field(StatusCodes.Status400BadRequest, "DriverUserId", "The driver must be an active member of your company."),
				AssetOutcome.CodeTaken => FailFields(StatusCodes.Status409Conflict, "AssetCodeTaken", message ?? "That Asset ID is already used.",
					new Dictionary<string, string[]> { ["AssetCode"] = [message ?? "Another asset already has that Asset ID."] }),
				AssetOutcome.Changed => Fail(StatusCodes.Status409Conflict, "AssetChanged", message ?? "Someone else changed this asset. Reload it and try again."),
				_ => throw new InvalidOperationException($"Unhandled outcome {outcome}"),
			};
		}

		private readonly IAssetsService mAssets;
		private readonly IAssetPhotosService mPhotos;
	}
}
