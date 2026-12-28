using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.CompanyModules
{
	/// <summary>
	/// Admin &gt; Connections: which modules the caller's company uses. Any signed-in user. Errors: 400 ValidationFailed, 404 ModuleNotFound.
	/// </summary>
	public class CompanyModulesController(ICompanyModulesService modules) : AuthAPIController
	{
		private const string Route = "/api/company-modules";

		[HttpGet(Route)]
		[ProducesResponseType(typeof(CompanyModulesDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanyModules(CancellationToken cancellationToken) => Ok(await modules.GetAsync(CompanyId, UserId, cancellationToken));

		[HttpGet(Route + "/history")]
		[ProducesResponseType(typeof(CompanyModuleHistoryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetCompanyModuleHistory([FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await modules.HistoryAsync(CompanyId, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpPut(Route + "/{key}")]
		[ProducesResponseType(typeof(CompanyModuleDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> SetCompanyModule([FromRoute] string key, [FromBody] CompanyModuleSaveDto body, CancellationToken cancellationToken)
		{
			if (body.IsOn is not { } isOn)
				return FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Say whether the module is on.", new Dictionary<string, string[]> { ["IsOn"] = ["Required."] });
			var module = await modules.SetAsync(CompanyId, UserId, key, isOn, cancellationToken);
			return module == null ? Fail(StatusCodes.Status404NotFound, "ModuleNotFound", "There is no such module.") : Ok(module);
		}
	}
}
