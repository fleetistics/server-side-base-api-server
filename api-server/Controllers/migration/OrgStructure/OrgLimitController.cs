using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.OrgStructure
{
	/// <summary>
	/// The switch "Limit people to their level" of the caller's company.
	/// Errors: 403 <c>OrgChangeNotAllowed</c>; 409 <c>OrgLimitNumbersChanged</c> (the people or assets changed since the preview).
	/// </summary>
	public class OrgLimitController(IOrgLimitService limit) : AuthAPIController
	{
		[HttpGet("/api/org/access")]
		[ProducesResponseType(typeof(OrgAccessDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetOrgAccess(CancellationToken cancellationToken) => Ok(await limit.AccessAsync(CompanyId, UserId, cancellationToken));

		/// <summary>What turning the switch on changes. <paramref name="noLevel"/> lists the people without a level instead of those who would see less.</summary>
		[HttpGet("/api/org/limit/preview")]
		[ProducesResponseType(typeof(OrgLimitPreviewDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> GetOrgLimitPreview([FromQuery] bool noLevel = false, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			await limit.PreviewAsync(CompanyId, UserId, noLevel, page, cancellationToken) is { } preview ? Ok(preview) : NotAllowed();

		[HttpPut("/api/org/limit")]
		[ProducesResponseType(typeof(OrgAccessDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SaveOrgLimit([FromBody] OrgLimitSaveDto body, CancellationToken cancellationToken) =>
			await limit.SaveAsync(CompanyId, UserId, SessionId, body, cancellationToken) switch
			{
				OrgLimitOutcome.NotAllowed => NotAllowed(),
				OrgLimitOutcome.NumbersChanged => Fail(StatusCodes.Status409Conflict, "OrgLimitNumbersChanged", "The people or vehicles changed meanwhile. Check the new numbers and save again."),
				_ => Ok(await limit.AccessAsync(CompanyId, UserId, cancellationToken)),
			};

		private ObjectResult NotAllowed() => Fail(StatusCodes.Status403Forbidden, "OrgChangeNotAllowed", "Only a System Admin of the organization can change it.");
	}
}
