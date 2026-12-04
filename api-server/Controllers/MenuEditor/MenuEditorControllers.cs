using api_server.Controllers.Base;
using api_server.Controllers.MenuEditor.Dto;
using api_server.Controllers.MenuEditor.Services;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Controllers.MenuEditor
{
	internal static class MenuEditorProblems
	{
		public static IActionResult Result(ControllerBase controller, MenuEditResult result) => result.Outcome switch
		{
			MenuEditOutcome.Done => controller.Ok(result.Editor),
			MenuEditOutcome.NoStandardMenu => controller.Problem(title: "No standard menu", detail: "There is no standard menu to edit.", statusCode: StatusCodes.Status404NotFound),
			MenuEditOutcome.VersionConflict => controller.Problem(title: "Menu changed", detail: "The menu was changed by someone else after you opened it. Reload it and make your changes again.", statusCode: StatusCodes.Status409Conflict),
			MenuEditOutcome.Invalid => controller.Problem(title: "Invalid menu", detail: result.Error, statusCode: StatusCodes.Status400BadRequest),
			_ => throw new InvalidOperationException("Unhandled outcome"),
		};
	}

	/// <summary>
	/// Portal Admin ▸ Developer ▸ Menu Admin: edits the standard menu every company starts with (application_menu with no owner).
	/// A save replaces the whole menu; the response is the saved menu.
	///
	/// NOTE: access is not restricted by role yet (see RolesAdminController). A change applies to every company that has not
	/// customised its menu.
	/// </summary>
	public class MenuAdminController : AuthAPIController
	{
		public MenuAdminController(IMenuEditorService editor)
		{
			mEditor = editor;
		}

		/// <summary>The standard menu as a flat list with its pages.</summary>
		[HttpGet("/api/admin/menu")]
		[ProducesResponseType(typeof(MenuEditorDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
			await mEditor.GetAsync(null, cancellationToken) is { } menu
				? Ok(menu)
				: MenuEditorProblems.Result(this, new MenuEditResult(MenuEditOutcome.NoStandardMenu));

		/// <summary>Saves the standard menu. 400 for an invalid menu, 409 when it changed since it was loaded.</summary>
		[HttpPut("/api/admin/menu")]
		[ProducesResponseType(typeof(MenuEditorDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Save([FromBody] SaveMenuDto request, CancellationToken cancellationToken) =>
			MenuEditorProblems.Result(this, await mEditor.SaveAsync(null, request, cancellationToken));

		private readonly IMenuEditorService mEditor;
	}

	/// <summary>
	/// Admin ▸ Menu: edits the menu of the caller's company (the company comes from the access token). Until the company saves a change
	/// it uses the standard menu; the first save copies the standard menu into the company's own menu, and DELETE goes back to the
	/// standard menu.
	///
	/// NOTE: access is not restricted by role yet. Any signed-in member of the company can call these endpoints.
	/// </summary>
	public class CompanyMenuController : AuthAPIController
	{
		public CompanyMenuController(IMenuEditorService editor)
		{
			mEditor = editor;
		}

		/// <summary>The company's menu (its own copy when customised, otherwise the standard menu) as a flat list with its pages.</summary>
		[HttpGet("/api/company/menu")]
		[ProducesResponseType(typeof(MenuEditorDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> Get(CancellationToken cancellationToken)
		{
			if (CompanyId is not int companyId) return Forbid();
			return await mEditor.GetAsync(companyId, cancellationToken) is { } menu
				? Ok(menu)
				: MenuEditorProblems.Result(this, new MenuEditResult(MenuEditOutcome.NoStandardMenu));
		}

		/// <summary>Saves the company's menu, copying the standard menu first when the company has none of its own. 400 for an invalid menu, 409 when it changed since it was loaded.</summary>
		[HttpPut("/api/company/menu")]
		[ProducesResponseType(typeof(MenuEditorDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Save([FromBody] SaveMenuDto request, CancellationToken cancellationToken)
		{
			if (CompanyId is not int companyId) return Forbid();
			return MenuEditorProblems.Result(this, await mEditor.SaveAsync(companyId, request, cancellationToken));
		}

		/// <summary>Deletes the company's own copy so it uses the standard menu again; the response is the standard menu. Nothing happens when the company has no copy.</summary>
		[HttpDelete("/api/company/menu")]
		[ProducesResponseType(typeof(MenuEditorDto), StatusCodes.Status200OK)]
		[ProducesResponseType(StatusCodes.Status403Forbidden)]
		public async Task<IActionResult> Reset(CancellationToken cancellationToken)
		{
			if (CompanyId is not int companyId) return Forbid();
			return MenuEditorProblems.Result(this, await mEditor.ResetAsync(companyId, cancellationToken));
		}

		private readonly IMenuEditorService mEditor;
	}
}
