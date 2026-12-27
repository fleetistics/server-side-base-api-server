using Microsoft.AspNetCore.Mvc;

namespace api_server.Jobs
{
	/// <summary>The jobs planned for one day against the clock, for the company of the session; any signed-in user.</summary>
	public class JobProgressController(IJobProgressService progress) : JobsAreaController
	{
		/// <summary>Without <c>date</c> the company's today.</summary>
		[HttpGet("/api/jobs/progress")]
		[ProducesResponseType(typeof(JobProgressDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetJobProgress([FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
			Ok(await progress.GetAsync(CompanyId, date, cancellationToken));
	}
}
