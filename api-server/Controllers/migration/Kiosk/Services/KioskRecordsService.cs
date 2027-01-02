using api_server.CompanySettings;
using api_server.FleetManagement;
using db_model.Kiosk;
using db_model.OrgStructure;
using db_model.TimeOff;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Kiosk
{
	public sealed record TimeCardEntry(int UserId, string? Name, string? Department, short ActionId, DateTime At, short StatusId);
	/// <summary>From and to are calendar days of the company, both included.</summary>
	public sealed record KioskEntryQuery(int? DepartmentId, short? StatusId, DateOnly? From, DateOnly? To);

	public sealed record KioskPhoto(KioskOutcome Outcome, Stream? Content = null);

	/// <summary>The records of the time clock: reading them and changing the status of an entry.</summary>
	public interface IKioskRecordsService
	{
		Task<KioskEntryPageDto> ListEntriesAsync(int companyId, int userId, KioskEntryQuery query, int page, int pageSize, CancellationToken cancellationToken);
		Task<KioskEntryDto?> ReadEntryAsync(int companyId, int? callerId, int id, CancellationToken cancellationToken);
		/// <summary>Every entry from the start of the first day to the end of the last, oldest first, with the status the records show.</summary>
		Task<List<TimeCardEntry>> TimeCardEntriesAsync(int companyId, int userId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
		Task<KioskResult<KioskEntryDto>> ChangeStatusAsync(int companyId, int userId, int id, KioskStatusChangeDto change, CancellationToken cancellationToken);
		Task<KioskSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<KioskGuestPageDto> ListGuestsAsync(int companyId, int userId, DateOnly? from, DateOnly? to, int page, int pageSize, CancellationToken cancellationToken);
		Task<KioskGuestDto?> ReadGuestByKeyAsync(int companyId, Guid key, CancellationToken cancellationToken);
		Task<KioskPhoto> EntryPhotoAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<KioskPhoto> GuestPhotoAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	public sealed class KioskRecordsService : IKioskRecordsService
	{
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		public KioskRecordsService(IRepository repository, ICompanySettingsService settings, IIncidentFileStore store, api_server.OrgAccess.IOrgAccessService access, TimeProvider time)
		{
			mAccess = access;
			mRepository = repository;
			mSettings = settings;
			mStore = store;
			mTime = time;
		}

		/// <summary>An entry with the status that is shown: that of the time-off request for PTO.</summary>
		private sealed class Row
		{
			public required KioskEntry Entry { get; init; }
			public TimeOffRequest? Request { get; init; }
			public short StatusId { get; init; }
		}

		private IQueryable<KioskEntry> Entries(int companyId) => mRepository.GetQueryable<KioskEntry>(e => e.CompanyId == companyId).AsNoTracking();

		/// <summary>The entries of the people of the caller's level.</summary>
		private async Task<IQueryable<KioskEntry>> SeenAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			mAccess.People(await mAccess.ReachAsync(companyId, userId, cancellationToken), Entries(companyId), e => (int?)e.UserId);

		/// <summary>A guest belongs to no person or vehicle: a limited person sees the ones they recorded.</summary>
		private async Task<IQueryable<KioskGuestVisit>> SeenGuestsAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			(await mAccess.ReachAsync(companyId, userId, cancellationToken)).IsAll ? Guests(companyId) : Guests(companyId).Where(g => g.RecordedByUserId == userId);

		private IQueryable<Row> Rows(int companyId, IQueryable<KioskEntry> entries)
		{
			var requests = mRepository.GetQueryable<TimeOffRequest>(r => r.CompanyId == companyId).AsNoTracking();
			return from e in entries
				join r in requests on e.TimeOffRequestId equals (int?)r.Id into found
				from r in found.DefaultIfEmpty()
				select new Row
				{
					Entry = e, Request = r,
					StatusId = r == null ? e.StatusId
						: r.StatusId == TimeOffStatus.Pending ? KioskStatus.Pending
						: r.StatusId == TimeOffStatus.Approved ? KioskStatus.Approved
						: r.StatusId == TimeOffStatus.Denied ? KioskStatus.Declined
						: KioskStatus.Cancelled,
				};
		}

		public async Task<KioskEntryPageDto> ListEntriesAsync(int companyId, int userId, KioskEntryQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			var entries = await SeenAsync(companyId, userId, cancellationToken);
			var (from, before) = await RangeAsync(companyId, query.From, query.To, cancellationToken);
			if (from != null) entries = entries.Where(e => e.OccurredDate >= from);
			if (before != null) entries = entries.Where(e => e.OccurredDate < before);
			if (query.DepartmentId is { } department)
			{
				var people = mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.IsMain && a.OrgUnitId == department).AsNoTracking();
				entries = entries.Where(e => people.Any(a => a.UserId == e.UserId));
			}
			var rows = Rows(companyId, entries);
			if (query.StatusId is { } status) rows = rows.Where(r => r.StatusId == status);
			var total = await rows.CountAsync(cancellationToken);
			var items = await rows.OrderByDescending(r => r.Entry.OccurredDate).ThenByDescending(r => r.Entry.Id).Skip(Skip(page, pageSize)).Take(pageSize)
				.ToListAsync(cancellationToken);
			return new KioskEntryPageDto { Items = await ToDtosAsync(companyId, items, cancellationToken), TotalMatching = total };
		}

		public async Task<List<TimeCardEntry>> TimeCardEntriesAsync(int companyId, int userId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
		{
			var entries = await SeenAsync(companyId, userId, cancellationToken);
			var (first, before) = await RangeAsync(companyId, from, to, cancellationToken);
			if (first != null) entries = entries.Where(e => e.OccurredDate >= first);
			if (before != null) entries = entries.Where(e => e.OccurredDate < before);
			var rows = await Rows(companyId, entries).OrderBy(r => r.Entry.OccurredDate).ThenBy(r => r.Entry.Id).ToListAsync(cancellationToken);
			var ids = rows.Select(r => r.Entry.UserId).Distinct().ToList();
			var names = await NamesAsync(ids, cancellationToken);
			var departments = await KioskPeople.DepartmentsAsync(mRepository, companyId, ids, cancellationToken);
			return rows.Select(r => new TimeCardEntry(r.Entry.UserId, names.GetValueOrDefault(r.Entry.UserId), departments.GetValueOrDefault(r.Entry.UserId), r.Entry.ActionId,
				r.Entry.OccurredDate, r.StatusId)).ToList();
		}

		public async Task<KioskEntryDto?> ReadEntryAsync(int companyId, int? callerId, int id, CancellationToken cancellationToken)
		{
			var entries = callerId is { } caller ? await SeenAsync(companyId, caller, cancellationToken) : Entries(companyId);
			var row = await Rows(companyId, entries.Where(e => e.Id == id)).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return null;
			var dto = (await ToDtosAsync(companyId, [row], cancellationToken))[0];
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			dto.Changes = await (from c in mRepository.GetQueryable<KioskEntryChange>(c => c.EntryId == id).AsNoTracking()
				join u in users on c.ChangedByUserId equals u.Id
				orderby c.Id
				select new KioskChangeDto { FromStatusId = c.FromStatusId, ToStatusId = c.ToStatusId, Note = c.Note, ChangedByName = u.DisplayName, ChangedDate = c.ChangedDate })
				.ToListAsync(cancellationToken);
			return dto;
		}

		// Names come from User, not from the membership: records of someone who left keep their name.
		private async Task<List<KioskEntryDto>> ToDtosAsync(int companyId, List<Row> rows, CancellationToken cancellationToken)
		{
			var ids = rows.SelectMany(r => new[] { r.Entry.UserId, r.Entry.RecordedByUserId, r.Entry.StatusByUserId ?? 0 }).Where(i => i != 0).Distinct().ToList();
			var names = await NamesAsync(ids, cancellationToken);
			var departments = await KioskPeople.DepartmentsAsync(mRepository, companyId, rows.Select(r => r.Entry.UserId).Distinct().ToList(), cancellationToken);
			return rows.Select(row =>
			{
				var e = row.Entry;
				return new KioskEntryDto
				{
					Id = e.Id, UserId = e.UserId, PersonName = names.GetValueOrDefault(e.UserId), Department = departments.GetValueOrDefault(e.UserId), ActionId = e.ActionId,
					OccurredDate = e.OccurredDate, IsUnusual = e.IsUnusual, HasPhoto = e.PhotoFileName != null, NoPhotoReasonId = e.NoPhotoReasonId, Latitude = e.Latitude,
					Longitude = e.Longitude, AccuracyMeters = e.AccuracyMeters, StatusId = row.StatusId, PtoNumber = row.Request?.Number, PtoTypeId = row.Request?.TypeId,
					PtoOtherType = row.Request?.OtherType, PtoStartDate = row.Request?.StartDate, PtoEndDate = row.Request?.EndDate,
					RecordedByName = names.GetValueOrDefault(e.RecordedByUserId), StatusByName = e.StatusByUserId is { } by ? names.GetValueOrDefault(by) : null,
					StatusDate = e.StatusDate, StatusNote = e.StatusNote,
				};
			}).ToList();
		}

		private async Task<Dictionary<int, string?>> NamesAsync(List<int> ids, CancellationToken cancellationToken) =>
			(await mRepository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName }).ToListAsync(cancellationToken))
				.ToDictionary(u => u.Id, u => (string?)u.DisplayName);

		public async Task<KioskResult<KioskEntryDto>> ChangeStatusAsync(int companyId, int userId, int id, KioskStatusChangeDto change, CancellationToken cancellationToken)
		{
			var note = WorkOrderRules.Text(change.Note);
			var outcome = KioskOutcome.Done;
			string? message = null;
			var db = mRepository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				outcome = KioskOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// Lock the row first: whoever comes second reads what the first one did.
				await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM kiosk_entry WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE""", cancellationToken);
				var row = await mRepository.GetQueryable<KioskEntry>(e => e.Id == id && e.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if (row == null || !await (await SeenAsync(companyId, userId, cancellationToken)).AnyAsync(e => e.Id == id, cancellationToken)) outcome = KioskOutcome.EntryNotFound;
				else if (row.ActionId == KioskAction.Pto) outcome = KioskOutcome.DecidedInTimeOff;
				// The same change once more: the first answer was lost.
				else if (row.StatusId == change.StatusId && row.StatusByUserId == userId && row.StatusNote == note) return;
				else if (row.StatusId != change.SeenStatusId)
				{
					outcome = KioskOutcome.EntryChanged;
					var who = row.StatusByUserId is { } by ? (await NamesAsync([by], cancellationToken)).GetValueOrDefault(by) : null;
					message = $"Already changed to {StatusName(row.StatusId)} by {who ?? "someone else"}.";
				}
				else
				{
					var now = mTime.GetUtcNow().UtcDateTime;
					mRepository.Create(new KioskEntryChange { EntryId = id, FromStatusId = row.StatusId, ToStatusId = change.StatusId, Note = note, ChangedByUserId = userId, ChangedDate = now });
					row.StatusId = change.StatusId;
					row.StatusByUserId = userId;
					row.StatusDate = now;
					row.StatusNote = note;
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				}
			});
			db.ChangeTracker.Clear();
			return outcome == KioskOutcome.Done ? new(outcome, await ReadEntryAsync(companyId, userId, id, cancellationToken)) : new(outcome, Message: message);
		}

		private static string StatusName(short status) => status switch
		{
			KioskStatus.Submitted => "Submitted",
			KioskStatus.Approved => "Approved",
			KioskStatus.Declined => "Declined",
			_ => "Pending",
		};

		public async Task<KioskSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var entries = await SeenAsync(companyId, userId, cancellationToken);
			var counts = await Rows(companyId, entries).GroupBy(r => r.StatusId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			int Of(short status) => counts.FirstOrDefault(c => c.Key == status)?.Count ?? 0;
			var mains = mRepository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.IsMain).AsNoTracking()
				.Where(a => entries.Any(e => e.UserId == a.UserId));
			var departments = await mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking().Where(u => mains.Any(a => a.OrgUnitId == u.Id))
				.OrderBy(u => u.Name).Select(u => new KioskDepartmentDto { Id = u.Id, Name = u.Name }).ToListAsync(cancellationToken);
			return new KioskSummaryDto
			{
				Total = counts.Sum(c => c.Count), Submitted = Of(KioskStatus.Submitted), Approved = Of(KioskStatus.Approved), Pending = Of(KioskStatus.Pending),
				Departments = departments,
			};
		}

		private IQueryable<KioskGuestVisit> Guests(int companyId) => mRepository.GetQueryable<KioskGuestVisit>(g => g.CompanyId == companyId).AsNoTracking();

		public async Task<KioskGuestPageDto> ListGuestsAsync(int companyId, int userId, DateOnly? fromDay, DateOnly? toDay, int page, int pageSize, CancellationToken cancellationToken)
		{
			var guests = await SeenGuestsAsync(companyId, userId, cancellationToken);
			var (from, before) = await RangeAsync(companyId, fromDay, toDay, cancellationToken);
			if (from != null) guests = guests.Where(g => g.OccurredDate >= from);
			if (before != null) guests = guests.Where(g => g.OccurredDate < before);
			var total = await guests.CountAsync(cancellationToken);
			var rows = await guests.OrderByDescending(g => g.OccurredDate).ThenByDescending(g => g.Id).Skip(Skip(page, pageSize)).Take(pageSize).ToListAsync(cancellationToken);
			var names = await NamesAsync(rows.Select(r => r.RecordedByUserId).Distinct().ToList(), cancellationToken);
			return new KioskGuestPageDto { Items = rows.Select(g => ToGuest(g, names.GetValueOrDefault(g.RecordedByUserId))).ToList(), TotalMatching = total };
		}

		public async Task<KioskGuestDto?> ReadGuestByKeyAsync(int companyId, Guid key, CancellationToken cancellationToken)
		{
			var guest = await Guests(companyId).FirstOrDefaultAsync(g => g.RequestKey == key, cancellationToken);
			return guest == null ? null : ToGuest(guest, (await NamesAsync([guest.RecordedByUserId], cancellationToken)).GetValueOrDefault(guest.RecordedByUserId));
		}

		private static KioskGuestDto ToGuest(KioskGuestVisit g, string? recordedBy) => new()
		{
			Id = g.Id, GuestName = g.GuestName, Visiting = g.Visiting, OccurredDate = g.OccurredDate, HasPhoto = g.PhotoFileName != null, NoPhotoReasonId = g.NoPhotoReasonId,
			Latitude = g.Latitude, Longitude = g.Longitude, AccuracyMeters = g.AccuracyMeters, RecordedByName = recordedBy,
		};

		public async Task<KioskPhoto> EntryPhotoAsync(int companyId, int userId, int id, CancellationToken cancellationToken) =>
			Open(await (await SeenAsync(companyId, userId, cancellationToken)).Where(e => e.Id == id).Select(e => e.PhotoFileName).FirstOrDefaultAsync(cancellationToken));

		public async Task<KioskPhoto> GuestPhotoAsync(int companyId, int userId, int id, CancellationToken cancellationToken) =>
			Open(await (await SeenGuestsAsync(companyId, userId, cancellationToken)).Where(g => g.Id == id).Select(g => g.PhotoFileName).FirstOrDefaultAsync(cancellationToken));

		private KioskPhoto Open(string? fileName)
		{
			if (fileName == null) return new(KioskOutcome.PhotoNotFound);
			if (!mStore.Available) return new(KioskOutcome.FileStorageUnavailable);
			var content = mStore.OpenRead(fileName);
			return content == null ? new(KioskOutcome.PhotoNotFound) : new(KioskOutcome.Done, content);
		}

		/// <summary>The instants the company's days begin and end at: from included, before excluded.</summary>
		private async Task<(DateTime? From, DateTime? Before)> RangeAsync(int companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
		{
			if (from == null && to == null) return (null, null);
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			TimeZoneInfo zone;
			try { zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
			catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { zone = TimeZoneInfo.Utc; }
			DateTime Start(DateOnly day)
			{
				var local = day.ToDateTime(TimeOnly.MinValue);
				// Some zones move their clocks at midnight: the day then begins later, or midnight comes twice and the first one begins it.
				while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
				var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
				return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
			}
			return (from is { } f && f > DateOnly.MinValue ? Start(f) : null, to is { } t && t < DateOnly.MaxValue ? Start(t.AddDays(1)) : null);
		}

		private static int Skip(int page, int pageSize) => (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly IIncidentFileStore mStore;
		private readonly TimeProvider mTime;
	}
}
