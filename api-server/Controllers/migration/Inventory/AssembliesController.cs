using api_server.Idempotency;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Inventory
{
	/// <summary>
	/// The kits of the company of the session; any signed-in user. What belongs to another company does not exist.
	/// Errors: 400 <c>ValidationFailed</c>; 404 <c>AssemblyNotFound</c>; 409 <c>AssemblyChanged</c>, <c>AssemblyCodeTaken</c>.
	/// </summary>
	public class AssembliesController(IAssemblyService assemblies) : InventoryController
	{
		[HttpGet("/api/inventory/assemblies")]
		[ProducesResponseType(typeof(AssemblyPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetAssemblies([FromQuery] string? search, [FromQuery] string? branch, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await assemblies.ListAsync(CompanyId, UserId, search, branch, Math.Clamp(page, 1, 1_000_000), cancellationToken));

		[HttpGet("/api/inventory/assemblies/{id:int}")]
		[ProducesResponseType(typeof(AssemblyDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetAssembly([FromRoute] int id, CancellationToken cancellationToken) => Respond(await assemblies.GetAsync(CompanyId, UserId, id, cancellationToken));

		/// <summary>Needs an <c>Idempotency-Key</c> header.</summary>
		[Idempotent]
		[HttpPost("/api/inventory/assemblies")]
		[ProducesResponseType(typeof(CreateAssemblyResultDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateAssembly([FromBody] CreateAssemblyDto body, CancellationToken cancellationToken) =>
			Respond(await assemblies.CreateAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPut("/api/inventory/assemblies/{id:int}")]
		[ProducesResponseType(typeof(AssemblyDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> UpdateAssembly([FromRoute] int id, [FromBody] UpdateAssemblyDto body, CancellationToken cancellationToken) =>
			Respond(await assemblies.UpdateAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpDelete("/api/inventory/assemblies/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> DeleteAssembly([FromRoute] int id, CancellationToken cancellationToken)
		{
			var outcome = await assemblies.DeleteAsync(CompanyId, UserId, id, cancellationToken);
			return outcome == StockOutcome.Done ? NoContent() : Failure(outcome, null, null);
		}
	}
}
