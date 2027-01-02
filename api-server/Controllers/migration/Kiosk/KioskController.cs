using api_server.Controllers.Base;
using db_model.Kiosk;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Kiosk
{
	/// <summary>
	/// The time clock of the caller's company, used on a shared device. Any member may call; every query is scoped to the CompanyId of the token. Nothing is deleted.
	/// An entry or guest is made once per RequestKey. Errors: 400 <c>ValidationFailed</c> (on the field); 404 <c>PersonNotFound</c>, <c>EntryNotFound</c>,
	/// <c>PhotoNotFound</c>; 409 <c>UnusualOrder</c>, <c>RequestOverlaps</c> (on the field), <c>EntryChanged</c>, <c>DecidedInTimeOff</c>; 503
	/// <c>FileStorageUnavailable</c>.
	/// </summary>
	public class KioskController : AuthAPIController
	{
		public KioskController(IKioskService kiosk, IKioskRecordsService records)
		{
			mKiosk = kiosk;
			mRecords = records;
		}

		[HttpGet("/api/kiosk/people")]
		[ProducesResponseType(typeof(List<KioskPersonDto>), StatusCodes.Status200OK)]
		public async Task<IActionResult> SearchKioskPeople([FromQuery] string? search, CancellationToken cancellationToken) =>
			Ok(await mKiosk.SearchAsync(CompanyId, search, cancellationToken));

		[HttpGet("/api/kiosk/people/{userId:int}")]
		[ProducesResponseType(typeof(KioskPersonDetailDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetKioskPerson([FromRoute] int userId, CancellationToken cancellationToken)
		{
			var person = await mKiosk.PersonAsync(CompanyId, userId, cancellationToken);
			return person == null ? Answer<KioskPersonDetailDto>(new(KioskOutcome.PersonNotFound)) : Ok(person);
		}

		[HttpPost("/api/kiosk/entries")]
		[ProducesResponseType(typeof(KioskEntryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> CreateKioskEntry([FromBody] KioskEntryCreateDto body, CancellationToken cancellationToken) =>
			Answer(await mKiosk.SubmitAsync(CompanyId, UserId, body, cancellationToken));

		[HttpPost("/api/kiosk/guests")]
		[ProducesResponseType(typeof(KioskGuestDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		public async Task<IActionResult> CreateKioskGuest([FromBody] KioskGuestCreateDto body, CancellationToken cancellationToken) =>
			Answer(await mKiosk.SignInGuestAsync(CompanyId, UserId, body, cancellationToken));

		/// <summary>Twenty entries, the newest first. From and to are days of the company.</summary>
		[HttpGet("/api/kiosk/entries")]
		[ProducesResponseType(typeof(KioskEntryPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetKioskEntries([FromQuery] int? departmentId, [FromQuery] short? statusId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
			[FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await mRecords.ListEntriesAsync(CompanyId, UserId, new KioskEntryQuery(departmentId, statusId, from, to), Math.Max(page, 1), KioskLimits.PageSize, cancellationToken));

		[HttpGet("/api/kiosk/entries/{id:int}")]
		[ProducesResponseType(typeof(KioskEntryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetKioskEntry([FromRoute] int id, CancellationToken cancellationToken)
		{
			var entry = await mRecords.ReadEntryAsync(CompanyId, UserId, id, cancellationToken);
			return entry == null ? Answer<KioskEntryDto>(new(KioskOutcome.EntryNotFound)) : Ok(entry);
		}

		[HttpPost("/api/kiosk/entries/{id:int}/status")]
		[ProducesResponseType(typeof(KioskEntryDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> ChangeKioskEntryStatus([FromRoute] int id, [FromBody] KioskStatusChangeDto body, CancellationToken cancellationToken) =>
			Answer(await mRecords.ChangeStatusAsync(CompanyId, UserId, id, body, cancellationToken));

		[HttpGet("/api/kiosk/guests")]
		[ProducesResponseType(typeof(KioskGuestPageDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetKioskGuests([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
			Ok(await mRecords.ListGuestsAsync(CompanyId, UserId, from, to, Math.Max(page, 1), KioskLimits.PageSize, cancellationToken));

		/// <summary>The figures of all entries and the departments for the filter.</summary>
		[HttpGet("/api/kiosk/summary")]
		[ProducesResponseType(typeof(KioskSummaryDto), StatusCodes.Status200OK)]
		public async Task<IActionResult> GetKioskSummary(CancellationToken cancellationToken) => Ok(await mRecords.SummaryAsync(CompanyId, UserId, cancellationToken));

		[HttpGet("/api/kiosk/entries/{id:int}/photo")]
		[Produces("image/jpeg", "application/json")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetKioskEntryPhoto([FromRoute] int id, CancellationToken cancellationToken) =>
			Picture(await mRecords.EntryPhotoAsync(CompanyId, UserId, id, cancellationToken));

		[HttpGet("/api/kiosk/guests/{id:int}/photo")]
		[Produces("image/jpeg", "application/json")]
		[ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> GetKioskGuestPhoto([FromRoute] int id, CancellationToken cancellationToken) =>
			Picture(await mRecords.GuestPhotoAsync(CompanyId, UserId, id, cancellationToken));

		private IActionResult Picture(KioskPhoto photo)
		{
			if (photo.Outcome != KioskOutcome.Done) return Answer<object>(new(photo.Outcome));
			Response.Headers.XContentTypeOptions = "nosniff";
			// A picture of a person: the browser does not keep it.
			Response.Headers.CacheControl = "private, no-store";
			return File(photo.Content!, "image/jpeg");
		}

		private IActionResult Answer<T>(KioskResult<T> result) where T : class
		{
			var code = result.Outcome.ToString();
			return result.Outcome switch
			{
				KioskOutcome.Done => Ok(result.Value),
				KioskOutcome.PersonNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such person."),
				KioskOutcome.EntryNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no such record."),
				KioskOutcome.PhotoNotFound => Fail(StatusCodes.Status404NotFound, code, "There is no picture."),
				KioskOutcome.Invalid => Field(StatusCodes.Status400BadRequest, "ValidationFailed", result.Field!, result.Message!),
				KioskOutcome.RequestOverlaps => Field(StatusCodes.Status409Conflict, code, result.Field!, result.Message!),
				KioskOutcome.UnusualOrder => Fail(StatusCodes.Status409Conflict, code, result.Message!),
				KioskOutcome.EntryChanged => Fail(StatusCodes.Status409Conflict, code, result.Message!),
				KioskOutcome.DecidedInTimeOff => Fail(StatusCodes.Status409Conflict, code, "Time off is decided in Time Off."),
				KioskOutcome.FileStorageUnavailable => Fail(StatusCodes.Status503ServiceUnavailable, code, "Pictures are not available at the moment."),
				_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
			};
		}

		private ObjectResult Field(int status, string code, string field, string message) =>
			FailFields(status, code, message, new Dictionary<string, string[]> { [field] = [message] });

		private readonly IKioskService mKiosk;
		private readonly IKioskRecordsService mRecords;
	}
}
