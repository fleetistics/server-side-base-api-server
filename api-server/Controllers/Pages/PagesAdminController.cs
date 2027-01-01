using api_server.Controllers.Base;
using api_server.Controllers.Pages.Dto;
using api_server.Controllers.Pages.Services;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.Pages
{
	/// <summary>
	/// The Portal Admin pages screen: the registry of the pages of the client applications (application_page), which the menu editors
	/// pick from. The portal sends the list of its own page files; nothing here reads source folders.
	///
	/// NOTE: access is not restricted by role yet (see RolesAdminController).
	/// </summary>
	public class PagesAdminController : AuthAPIController
	{
		public PagesAdminController(IApplicationPagesService pages)
		{
			mPages = pages;
		}

		/// <summary>The pages, by path; of one client application when clientApplicationId is given.</summary>
		[HttpGet("/api/admin/pages")]
		[ProducesResponseType(typeof(IReadOnlyList<ApplicationPageDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> List([FromQuery] short? clientApplicationId, CancellationToken cancellationToken) =>
			Ok(await mPages.ListAsync(clientApplicationId, cancellationToken));

		/// <summary>Makes the registry match the application's page files: adds new pages, restores returned ones, gives moved ones their new path, marks the gone ones missing.</summary>
		[HttpPost("/api/admin/pages/sync")]
		[ProducesResponseType(typeof(SyncPagesResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> Sync([FromBody] SyncPagesDto request, CancellationToken cancellationToken)
		{
			var (outcome, result) = await mPages.SyncAsync(request, cancellationToken);
			return outcome switch
			{
				PagesOutcome.Done => Ok(result),
				PagesOutcome.TooManyPaths => Problem(title: "Too many pages", detail: $"At most {ApplicationPageRules.MaxPaths} pages.", statusCode: StatusCodes.Status400BadRequest),
				PagesOutcome.NoPages => Problem(title: "No pages", detail: "The list of page files is empty. Reload the portal and try again.", statusCode: StatusCodes.Status400BadRequest),
				_ => Problem(title: "Invalid page path", detail: "A page path is empty, repeated, longer than 300 characters or has characters a file path does not.", statusCode: StatusCodes.Status400BadRequest),
			};
		}

		/// <summary>
		/// Replaces a page's title, description, "not for menu" flag and company permission level (all four are stored as sent). 400 for
		/// a text that is too long or a level that does not exist, 404 for an unknown page.
		/// </summary>
		[HttpPut("/api/admin/pages/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> Update(int id, [FromBody] UpdatePageDto request, CancellationToken cancellationToken) =>
			await mPages.UpdateAsync(id, request, cancellationToken) switch
			{
				PagesOutcome.Done => NoContent(),
				PagesOutcome.InvalidFields => Problem(title: "Invalid page", detail: $"A title has at most {ApplicationPageRules.MaxTitleLength} characters, a description {ApplicationPageRules.MaxDescriptionLength}, and the level is 1 (site owner), 2 (dealer) or 3 (account).", statusCode: StatusCodes.Status400BadRequest),
				_ => Problem(title: "Not Found", detail: $"There is no page with id {id}.", statusCode: StatusCodes.Status404NotFound),
			};

		private readonly IApplicationPagesService mPages;
	}
}
