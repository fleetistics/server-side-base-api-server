using System.Globalization;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.TimeOff;
using db_model.Kiosk;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Kiosk
{
	public enum KioskOutcome
	{
		Done,
		PersonNotFound,
		/// <summary>There is no such entry or guest in the caller's company.</summary>
		EntryNotFound,
		PhotoNotFound,
		/// <summary>A field cannot be accepted; see Field and Message.</summary>
		Invalid,
		UnusualOrder,
		RequestOverlaps,
		EntryChanged,
		DecidedInTimeOff,
		FileStorageUnavailable,
	}

	public sealed record KioskResult<T>(KioskOutcome Outcome, T? Value = null, string? Field = null, string? Message = null) where T : class;

	/// <summary>The device side of the time clock. Names of guests, photos and locations are never logged.</summary>
	public interface IKioskService
	{
		/// <summary>At most eight members whose name holds the text; nothing for less than two letters.</summary>
		Task<List<KioskPersonDto>> SearchAsync(int companyId, string? search, CancellationToken cancellationToken);
		Task<KioskPersonDetailDto?> PersonAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Saves one entry; the same key again gives the stored one.</summary>
		Task<KioskResult<KioskEntryDto>> SubmitAsync(int companyId, int deviceUserId, KioskEntryCreateDto request, CancellationToken cancellationToken);
		Task<KioskResult<KioskGuestDto>> SignInGuestAsync(int companyId, int deviceUserId, KioskGuestCreateDto request, CancellationToken cancellationToken);
	}

	public sealed class KioskService : IKioskService
	{
		public KioskService(IRepository repository, IKioskRecordsService records, ITimeOffService timeOff, IIncidentFileStore store, IWorkOrderPhotoProcessor processor,
			ICompanySettingsService settings, TimeProvider time, ILogger<KioskService> logger)
		{
			mRepository = repository;
			mRecords = records;
			mTimeOff = timeOff;
			mStore = store;
			mProcessor = processor;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		public async Task<List<KioskPersonDto>> SearchAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			var term = WorkOrderRules.Text(search)?.ToLower();
			if (term == null || term.Length < KioskLimits.SearchMin) return [];
			// The column uses a nondeterministic collation, which LIKE cannot work with.
			var found = await KioskPeople.Members(mRepository, companyId)
				.Where(u => u.DisplayName != null && EF.Functions.Collate(u.DisplayName, "default").ToLower().Contains(term))
				.OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Take(KioskLimits.SearchResults)
				.Select(u => new { u.Id, u.DisplayName }).ToListAsync(cancellationToken);
			var departments = await KioskPeople.DepartmentsAsync(mRepository, companyId, found.Select(f => f.Id).ToList(), cancellationToken);
			return found.Select(f => new KioskPersonDto { UserId = f.Id, Name = f.DisplayName, Department = departments.GetValueOrDefault(f.Id) }).ToList();
		}

		public async Task<KioskPersonDetailDto?> PersonAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var person = await KioskPeople.Members(mRepository, companyId).Where(u => u.Id == userId).Select(u => new { u.Id, u.DisplayName }).FirstOrDefaultAsync(cancellationToken);
			if (person == null) return null;
			var departments = await KioskPeople.DepartmentsAsync(mRepository, companyId, [userId], cancellationToken);
			var last = await LastActionAsync(companyId, userId, cancellationToken);
			return new KioskPersonDetailDto
			{
				UserId = person.Id, Name = person.DisplayName, Department = departments.GetValueOrDefault(userId), LastActionId = last?.ActionId, LastActionDate = last?.OccurredDate,
			};
		}

		public async Task<KioskResult<KioskEntryDto>> SubmitAsync(int companyId, int deviceUserId, KioskEntryCreateDto request, CancellationToken cancellationToken)
		{
			// A repeated tap or a lost answer: what is stored is the answer, whatever has changed since.
			if (await StoredAsync(companyId, request.RequestKey, cancellationToken) is { } stored) return stored;
			if (!await KioskPeople.Members(mRepository, companyId).AnyAsync(u => u.Id == request.UserId, cancellationToken)) return new(KioskOutcome.PersonNotFound);
			var pto = request.ActionId == KioskAction.Pto;
			if (pto && request.PtoStartDate < await TodayAsync(companyId, cancellationToken))
				return new(KioskOutcome.Invalid, Field: nameof(request.PtoStartDate), Message: "The first day cannot be in the past.");

			var (refused, fileName, reason) = await StorePhotoAsync(request, cancellationToken);
			if (refused) return new(KioskOutcome.Invalid, Field: nameof(request.Photo), Message: "This picture cannot be read. Take it again.");

			KioskEntry NewEntry() => new()
			{
				CompanyId = companyId, UserId = request.UserId, ActionId = request.ActionId, OccurredDate = Now(), RecordedByUserId = deviceUserId,
				RequestKey = request.RequestKey, PhotoFileName = fileName, NoPhotoReasonId = reason, Latitude = request.Latitude, Longitude = request.Longitude,
				AccuracyMeters = request.Latitude == null ? null : request.AccuracyMeters, StatusId = KioskStatus.Submitted,
			};

			try
			{
				if (!pto) return await SaveEntryAsync(companyId, request, NewEntry, cancellationToken);

				var absence = new TimeOffCreateDto
				{
					TypeId = request.PtoTypeId, OtherType = request.PtoTypeId == db_model.TimeOff.TimeOffType.Other ? request.PtoOtherType : null,
					StartDate = request.PtoStartDate, EndDate = request.PtoEndDate, Reason = request.PtoNote,
				};
				// The request and the entry are saved together or not at all.
				var result = await mTimeOff.CreateAsync(companyId, request.UserId, absence, async timeOffRequestId =>
				{
					var entry = NewEntry();
					entry.TimeOffRequestId = timeOffRequestId;
					mRepository.Create(entry);
					await mRepository.SaveAsync(cancellationToken);
				}, cancellationToken);
				// The first of two equal requests may just have been saved: it then overlaps with the second.
				if (await StoredAsync(companyId, request.RequestKey, cancellationToken) is { } saved) return saved;
				var field = result.Field switch
				{
					nameof(absence.EndDate) => nameof(request.PtoEndDate),
					nameof(absence.StartDate) => nameof(request.PtoStartDate),
					_ => result.Field,
				};
				return result.Outcome switch
				{
					TimeOffOutcome.RequestOverlaps => new(KioskOutcome.RequestOverlaps, Field: field, Message: result.Message),
					TimeOffOutcome.Invalid => new(KioskOutcome.Invalid, Field: field, Message: result.Message),
					_ => throw new InvalidOperationException($"Unhandled outcome {result.Outcome}"),
				};
			}
			finally
			{
				await DropUnusedPhotoAsync(fileName, name => mRepository.GetQueryable<KioskEntry>(e => e.PhotoFileName == name && e.CompanyId == companyId));
			}
		}

		private async Task<KioskResult<KioskEntryDto>> SaveEntryAsync(int companyId, KioskEntryCreateDto request, Func<KioskEntry> newEntry, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			string? warning = null;
			await InLockAsync(companyId, async () =>
			{
				warning = null;
				// Looked up again under the lock: a second request with this key may have waited for the first.
				if (await mRepository.GetQueryable<KioskEntry>(e => e.CompanyId == companyId && e.RequestKey == request.RequestKey).AsNoTracking().AnyAsync(cancellationToken))
					return false;
				var last = await LastActionAsync(companyId, request.UserId, cancellationToken);
				var unusual = Unusual(request.ActionId, last, zoneId);
				if (unusual != null && !request.ConfirmUnusual)
				{
					warning = unusual;
					return false;
				}
				var entry = newEntry();
				entry.IsUnusual = unusual != null;
				mRepository.Create(entry);
				await mRepository.SaveAsync(cancellationToken);
				return true;
			}, cancellationToken);
			if (warning != null) return new(KioskOutcome.UnusualOrder, Message: warning);
			return await StoredAsync(companyId, request.RequestKey, cancellationToken) ?? throw new InvalidOperationException("The kiosk entry was not saved.");
		}

		/// <summary>The sentence of the warning, or null when the action follows the last one.</summary>
		private string? Unusual(short action, KioskEntry? last, string zoneId)
		{
			var clockedIn = last != null && last.ActionId != KioskAction.ClockOut;
			if (last != null && last.ActionId == action)
			{
				var did = action switch
				{
					KioskAction.ClockIn => "clocked in",
					KioskAction.ClockOut => "clocked out",
					KioskAction.Break => "started a break",
					_ => "started personal time",
				};
				return $"You already {did} {When(last.OccurredDate, zoneId)}.";
			}
			return action != KioskAction.ClockIn && !clockedIn ? "You are not clocked in." : null;
		}

		private string When(DateTime instant, string zoneId)
		{
			TimeZoneInfo zone;
			try { zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
			catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { zone = TimeZoneInfo.Utc; }
			var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(instant, DateTimeKind.Utc), zone);
			var today = TimeZoneInfo.ConvertTimeFromUtc(Now(), zone).Date;
			var time = local.ToString("h:mm tt", CultureInfo.InvariantCulture);
			return local.Date == today ? $"at {time}" : $"on {local.ToString("MMM d", CultureInfo.InvariantCulture)} at {time}";
		}

		private Task<KioskEntry?> LastActionAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<KioskEntry>(e => e.CompanyId == companyId && e.UserId == userId && e.ActionId != KioskAction.Pto).AsNoTracking()
				.OrderByDescending(e => e.OccurredDate).ThenByDescending(e => e.Id).FirstOrDefaultAsync(cancellationToken);

		private async Task<KioskResult<KioskEntryDto>?> StoredAsync(int companyId, Guid key, CancellationToken cancellationToken)
		{
			var id = await mRepository.GetQueryable<KioskEntry>(e => e.CompanyId == companyId && e.RequestKey == key).AsNoTracking().Select(e => e.Id)
				.FirstOrDefaultAsync(cancellationToken);
			return id == 0 ? null : new(KioskOutcome.Done, await mRecords.ReadEntryAsync(companyId, null, id, cancellationToken));
		}

		public async Task<KioskResult<KioskGuestDto>> SignInGuestAsync(int companyId, int deviceUserId, KioskGuestCreateDto request, CancellationToken cancellationToken)
		{
			if (await mRecords.ReadGuestByKeyAsync(companyId, request.RequestKey, cancellationToken) is { } stored) return new(KioskOutcome.Done, stored);
			var (refused, fileName, reason) = await StorePhotoAsync(request, cancellationToken);
			if (refused) return new(KioskOutcome.Invalid, Field: nameof(request.Photo), Message: "This picture cannot be read. Take it again.");
			try
			{
				await InLockAsync(companyId, async () =>
				{
					if (await mRepository.GetQueryable<KioskGuestVisit>(g => g.CompanyId == companyId && g.RequestKey == request.RequestKey).AsNoTracking().AnyAsync(cancellationToken))
						return false;
					mRepository.Create(new KioskGuestVisit
					{
						CompanyId = companyId, GuestName = WorkOrderRules.Text(request.GuestName)!, Visiting = WorkOrderRules.Text(request.Visiting)!, OccurredDate = Now(),
						RecordedByUserId = deviceUserId, RequestKey = request.RequestKey, PhotoFileName = fileName, NoPhotoReasonId = reason, Latitude = request.Latitude,
						Longitude = request.Longitude, AccuracyMeters = request.Latitude == null ? null : request.AccuracyMeters,
					});
					await mRepository.SaveAsync(cancellationToken);
					return true;
				}, cancellationToken);
				return new(KioskOutcome.Done, await mRecords.ReadGuestByKeyAsync(companyId, request.RequestKey, cancellationToken)
					?? throw new InvalidOperationException("The guest visit was not saved."));
			}
			finally
			{
				await DropUnusedPhotoAsync(fileName, name => mRepository.GetQueryable<KioskGuestVisit>(g => g.PhotoFileName == name && g.CompanyId == companyId));
			}
		}

		/// <summary>The file first, then the row. When the storage fails the entry is saved without a picture, so nobody is stuck.</summary>
		private async Task<(bool Refused, string? FileName, short? Reason)> StorePhotoAsync(KioskCaptureDto request, CancellationToken cancellationToken)
		{
			if (request.Photo is not { Length: > 0 } photo) return (false, null, request.NoPhotoReasonId);
			var processed = await mProcessor.ProcessAsync(photo, cancellationToken);
			if (processed == null) return (true, null, null);
			var fileName = Guid.NewGuid().ToString("N") + ".jpg";
			try
			{
				if (mStore.Available && await mStore.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken) != null) return (false, fileName, null);
				mLogger.LogError("A kiosk picture could not be stored: the file storage is unavailable");
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				mLogger.LogError(e, "A kiosk picture could not be stored");
			}
			return (false, null, KioskNoPhoto.NotStored);
		}

		/// <summary>Removes a written picture that no row holds. It is kept when that cannot be found out.</summary>
		private async Task DropUnusedPhotoAsync<T>(string? fileName, Func<string, IQueryable<T>> holders) where T : class
		{
			if (fileName == null) return;
			try
			{
				mRepository.DbContext.ChangeTracker.Clear();
				if (!await holders(fileName).AsNoTracking().AnyAsync(CancellationToken.None)) mStore.Delete(fileName);
			}
			catch (Exception e)
			{
				mLogger.LogError(e, "The kiosk picture {FileName} may be unused; it is kept", fileName);
			}
		}

		/// <summary>Runs <paramref name="work"/> under the company's lock and commits when it returns true. It may run again.</summary>
		private async Task InLockAsync(int companyId, Func<Task<bool>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				await KioskCompanyLock.WaitAsync(mRepository, companyId, cancellationToken);
				if (await work()) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);

		private DateTime Now() => mTime.GetUtcNow().UtcDateTime;

		private readonly IRepository mRepository;
		private readonly IKioskRecordsService mRecords;
		private readonly ITimeOffService mTimeOff;
		private readonly IIncidentFileStore mStore;
		private readonly IWorkOrderPhotoProcessor mProcessor;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly ILogger<KioskService> mLogger;
	}
}
