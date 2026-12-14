using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapIcons
{
	/// <summary>
	/// The platform's default icon assignments (companyMapIcons_spec.md section 8). Portal owners only: 403 <c>NotAllowed</c>,
	/// 409 <c>MapIconChanged</c> when another seed ran at the same moment.
	/// </summary>
	public class MapIconDefaultsController : AuthAPIController
	{
		public MapIconDefaultsController(IMapIconDefaultsSeeder seeder)
		{
			mSeeder = seeder;
		}

		/// <summary>
		/// Adds the platform default rows that are missing, looking the icons up by pack code, so it is run after the pack import and can be run
		/// again at any time: rows that exist are never changed, and a default whose icon is not in the library yet is listed in
		/// <c>Problems</c> and skipped. <c>DryRun</c> only says what would happen.
		/// </summary>
		[HttpPost("/api/map-icons/defaults/seed")]
		[ProducesResponseType(typeof(SeedMapIconDefaultsResponseData), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> SeedDefaults([FromQuery] bool dryRun, CancellationToken cancellationToken)
		{
			var result = await mSeeder.SeedAsync(UserId, dryRun, cancellationToken);
			return result.Outcome switch
			{
				MapIconOutcome.Done => Ok(result.Value),
				MapIconOutcome.NotAllowed => Fail(StatusCodes.Status403Forbidden, nameof(MapIconOutcome.NotAllowed), "Only the portal owner can seed the default icons."),
				MapIconOutcome.Conflict => Fail(StatusCodes.Status409Conflict, "MapIconChanged", "The default icons changed while this was running. Try again."),
				_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
			};
		}

		private readonly IMapIconDefaultsSeeder mSeeder;
	}
}
