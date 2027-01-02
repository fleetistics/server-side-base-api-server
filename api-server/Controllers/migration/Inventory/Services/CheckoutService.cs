using db_model.Notifications;
using System.Globalization;
using api_server.CompanySettings;
using api_server.Training;
using db_model.Inventory;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	/// <summary>The filters of the register. <c>Status</c>: open (when empty), due-soon, overdue, returned or all. <c>Branch</c> is a unit id or "none".</summary>
	public sealed record CheckoutQuery(string? Status, int? Person, string? Branch, string? Search);

	public interface ICheckoutService
	{
		Task<CheckoutPageDto> ListAsync(int companyId, int userId, CheckoutQuery query, int page, CancellationToken cancellationToken);
		Task<CheckoutSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<StockResult<CheckoutDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<StockResult<CreateCheckoutResultDto>> CreateAsync(int companyId, int userId, CreateCheckoutDto request, CancellationToken cancellationToken, string? portalUrl = null);
		Task<StockResult<CheckoutDto>> ReturnAsync(int companyId, int userId, int id, ReturnCheckoutDto request, CancellationToken cancellationToken);
		/// <summary>The members of the company, and those who left and still have a check-out on record.</summary>
		Task<List<CheckoutPersonDto>> PeopleAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	public sealed class CheckoutService(IRepository repository, IStockService stock, IStockMovementService movements, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : ICheckoutService
	{
		public const int PageSize = 50;
		private const string Source = "Check-out";
		private static readonly string[] ConditionNames = ["NA", "Operational", "Out of Service", "End of Life"];

		private sealed class Row
		{
			public StockCheckout Checkout { get; set; } = default!;
			public int? OrgUnitId { get; set; }
			public string? OrgUnitName { get; set; }
			public bool HasPicture { get; set; }
			public int PartCount { get; set; }
			public int UnitsPerOne { get; set; }
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private IQueryable<StockCheckout> Checkouts(api_server.OrgAccess.OrgReach reach) => CheckoutStock.Seen(repository, access, reach).AsNoTracking();

		/// <summary>The branch of a check-out is the one its item or kit has now.</summary>
		private IQueryable<Row> Rows(api_server.OrgAccess.OrgReach reach)
		{
			var companyId = reach.CompanyId;
			var parts = repository.GetQueryable<StockCheckoutPart>();
			var pictures = repository.GetQueryable<StockItemFile>(f => f.CompanyId == companyId && f.KindId == StockItemFileKind.Picture);
			return from c in Checkouts(reach)
				join i in repository.GetQueryable<StockItem>(i => i.CompanyId == companyId) on c.ItemId equals (int?)i.Id into items
				from i in items.DefaultIfEmpty()
				join a in repository.GetQueryable<StockAssembly>(a => a.CompanyId == companyId) on c.AssemblyId equals (int?)a.Id into assemblies
				from a in assemblies.DefaultIfEmpty()
				join u in repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId) on (i != null ? i.OrgUnitId : a.OrgUnitId) equals (int?)u.Id into units
				from u in units.DefaultIfEmpty()
				select new Row
				{
					Checkout = c,
					OrgUnitId = i != null ? i.OrgUnitId : a.OrgUnitId,
					OrgUnitName = u == null ? null : u.Name,
					HasPicture = pictures.Any(f => (int?)f.ItemId == c.ItemId),
					PartCount = parts.Count(p => p.CheckoutId == c.Id),
					UnitsPerOne = parts.Where(p => p.CheckoutId == c.Id).Sum(p => p.Quantity),
				};
		}

		private async Task<List<TrainingMember>> SeenMembersAsync(api_server.OrgAccess.OrgReach reach, IEnumerable<TrainingMember> members, CancellationToken cancellationToken)
		{
			var persons = (await access.PersonIds(reach).ToListAsync(cancellationToken)).ToHashSet();
			return members.Where(m => m.UserId == reach.UserId || persons.Contains(m.UserId)).ToList();
		}

		private async Task<Dictionary<int, TrainingMember>> MembersAsync(int companyId, CancellationToken cancellationToken) =>
			(await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).GroupBy(m => m.UserId).ToDictionary(g => g.Key, g => g.First());

		private async Task<Dictionary<int, StockCheckoutReminder>> RemindersAsync(int companyId, List<int> checkoutIds, CancellationToken cancellationToken) =>
			await repository.GetQueryable<StockCheckoutReminder>(r => r.CompanyId == companyId && checkoutIds.Contains(r.CheckoutId)).AsNoTracking()
				.ToDictionaryAsync(r => r.CheckoutId, cancellationToken);

		/// <summary>The latest reminder notice about the check-out and the state of its email.</summary>
		private async Task<CheckoutLastReminderDto?> LastReminderAsync(int companyId, int checkoutId, CancellationToken cancellationToken)
		{
			var links = repository.GetQueryable<StockCheckoutNotice>(l => l.CheckoutId == checkoutId);
			var notice = await repository.GetQueryable<CompanyNotice>(n => n.CompanyId == companyId && links.Any(l => l.NoticeId == n.Id)).AsNoTracking()
				.OrderByDescending(n => n.Id).Select(n => new { n.Id, n.CreationDate }).FirstOrDefaultAsync(cancellationToken);
			if (notice == null) return null;
			var email = await repository.GetQueryable<NotificationEmail>(e => e.NoticeId == notice.Id).AsNoTracking().OrderByDescending(e => e.Id)
				.Select(e => new { e.EmailStatusId, e.Problem }).FirstOrDefaultAsync(cancellationToken);
			return new CheckoutLastReminderDto { Date = notice.CreationDate, EmailStatusId = email?.EmailStatusId, Problem = email?.Problem };
		}

		private static CheckoutRowDto ToDto(Row r, IReadOnlyDictionary<int, TrainingMember> members, IReadOnlyDictionary<int, StockCheckoutReminder> reminders)
		{
			var c = r.Checkout;
			var member = members.GetValueOrDefault(c.PersonUserId);
			var reminder = reminders.GetValueOrDefault(c.Id);
			return new CheckoutRowDto
			{
				Id = c.Id, ItemId = c.ItemId, AssemblyId = c.AssemblyId, Name = c.Name, Code = c.Code, HasPicture = r.HasPicture, PartCount = r.PartCount,
				Quantity = c.Quantity, Units = (long)r.UnitsPerOne * c.Quantity, PersonUserId = c.PersonUserId, PersonName = c.PersonName, PersonLeft = member == null,
				PersonRole = member?.Role, AssetJob = c.AssetJob, OrgUnitName = r.OrgUnitName, OutDate = c.OutDate, DueDate = c.DueDate, ReturnedDate = c.ReturnedDate,
				ReminderOn = reminder?.IsOn ?? false, ReminderDays = reminder?.DaysBefore,
			};
		}

		private static string Like(string value) => "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

		public async Task<CheckoutPageDto> ListAsync(int companyId, int userId, CheckoutQuery query, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var today = await TodayAsync(companyId, cancellationToken);
			var rows = Rows(reach);
			var dueSoon = DueSoon(Checkouts(reach), today).Select(c => c.Id);
			rows = query.Status switch
			{
				"due-soon" => rows.Where(r => dueSoon.Contains(r.Checkout.Id)),
				"all" => rows,
				"returned" => rows.Where(r => r.Checkout.ReturnedDate != null),
				"overdue" => rows.Where(r => r.Checkout.ReturnedDate == null && r.Checkout.DueDate < today),
				_ => rows.Where(r => r.Checkout.ReturnedDate == null),
			};
			if (query.Person is { } person) rows = rows.Where(r => r.Checkout.PersonUserId == person);
			if (query.Branch == "none") rows = rows.Where(r => r.OrgUnitId == null);
			else if (int.TryParse(query.Branch, NumberStyles.None, CultureInfo.InvariantCulture, out var branch)) rows = rows.Where(r => r.OrgUnitId == branch);
			if (!string.IsNullOrWhiteSpace(query.Search))
			{
				// The copied columns have the database's default collation, which ILIKE works with.
				var like = Like(query.Search.Trim());
				rows = rows.Where(r => EF.Functions.ILike(r.Checkout.Name, like, "\\") || EF.Functions.ILike(r.Checkout.Code, like, "\\") || EF.Functions.ILike(r.Checkout.PersonName, like, "\\")
					|| (r.Checkout.AssetJob != null && EF.Functions.ILike(r.Checkout.AssetJob, like, "\\")) || (r.Checkout.Note != null && EF.Functions.ILike(r.Checkout.Note, like, "\\")));
			}
			var total = await rows.CountAsync(cancellationToken);
			// What is out first, the soonest due on top; then what is back, the newest first.
			var found = await rows.OrderBy(r => r.Checkout.ReturnedDate != null).ThenByDescending(r => r.Checkout.ReturnedDate)
				.ThenBy(r => r.Checkout.ReturnedDate == null ? r.Checkout.DueDate : DateOnly.MinValue).ThenBy(r => r.Checkout.Id)
				.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var members = await MembersAsync(companyId, cancellationToken);
			var reminders = await RemindersAsync(companyId, found.Select(r => r.Checkout.Id).ToList(), cancellationToken);
			return new CheckoutPageDto
			{
				Items = found.Select(r => ToDto(r, members, reminders)).ToList(),
				Total = total,
				All = await Checkouts(reach).CountAsync(cancellationToken),
				Today = today,
			};
		}

		/// <summary>Not returned and due from today to seven days ahead: the Due Within 7 Days figure and its list.</summary>
		private static IQueryable<StockCheckout> DueSoon(IQueryable<StockCheckout> checkouts, DateOnly today)
		{
			var last = today.AddDays(7);
			return checkouts.Where(c => c.ReturnedDate == null && c.DueDate >= today && c.DueDate <= last);
		}

		public async Task<CheckoutSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var today = await TodayAsync(companyId, cancellationToken);
			var open = Checkouts(reach).Where(c => c.ReturnedDate == null);
			return new CheckoutSummaryDto
			{
				Active = await open.CountAsync(cancellationToken),
				UnitsOut = await (from c in open
								  join p in repository.GetQueryable<StockCheckoutPart>() on c.Id equals p.CheckoutId
								  select (long)p.Quantity * c.Quantity).SumAsync(cancellationToken),
				DueSoon = await DueSoon(Checkouts(reach), today).CountAsync(cancellationToken),
				Overdue = await open.CountAsync(c => c.DueDate < today, cancellationToken),
			};
		}

		public async Task<StockResult<CheckoutDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var row = await Rows(reach).Where(r => r.Checkout.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return StockOutcome.CheckoutNotFound;
			var c = row.Checkout;
			var parts = await repository.GetQueryable<StockCheckoutPart>(p => p.CheckoutId == id).AsNoTracking().ToListAsync(cancellationToken);
			var items = await stock.ItemsAsync(companyId, parts.Select(p => p.ItemId).ToList(), cancellationToken);
			var members = await MembersAsync(companyId, cancellationToken);
			var users = await repository.GetQueryable<User>(u => u.Id == c.CreatedByUserId || u.Id == c.ReturnedByUserId).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName }).ToListAsync(cancellationToken);
			string? NameOf(int? userId) => users.Where(u => u.Id == userId).Select(u => TrainingMembers.NameOf(u.DisplayName, u.FirstName, u.LastName)).FirstOrDefault();
			return new(StockOutcome.Done, new CheckoutDto
			{
				Row = ToDto(row, members, await RemindersAsync(companyId, [id], cancellationToken)), LastReminder = await LastReminderAsync(companyId, id, cancellationToken),
				PersonEmail = members.GetValueOrDefault(c.PersonUserId)?.Email, Note = c.Note, CreatedBy = NameOf(c.CreatedByUserId),
				CreationDate = c.CreationDate, ReturnStateId = c.ReturnStateId, ReturnedBy = NameOf(c.ReturnedByUserId), ReturnRecordedDate = c.ReturnRecordedDate,
				Today = await TodayAsync(companyId, cancellationToken),
				Parts = parts.Select(p => new CheckoutPartDto
				{
					ItemId = p.ItemId, Name = items[p.ItemId].Name, PartNumber = items[p.ItemId].PartNumber, LocationName = items[p.ItemId].LocationName,
					HasPicture = items[p.ItemId].HasPicture, Quantity = p.Quantity, Units = (long)p.Quantity * c.Quantity,
				}).OrderBy(p => p.Name).ThenBy(p => p.ItemId).ToList(),
			});
		}

		private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		public async Task<StockResult<CreateCheckoutResultDto>> CreateAsync(int companyId, int userId, CreateCheckoutDto request, CancellationToken cancellationToken,
			string? portalUrl = null)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			var today = await TodayAsync(companyId, cancellationToken);
			var assetJob = Clean(request.AssetJob);
			var note = Clean(request.Note);
			if ((request.ItemId == null) == (request.AssemblyId == null)) Bad("ItemId", "Choose an item or a kit.");
			if (request.Quantity is < 1 or > CheckoutLimits.PartUnits) Bad("Quantity", $"Enter a whole number from 1 to {CheckoutLimits.PartUnits:N0}.");
			if (request.OutDate == null) Bad("OutDate", "Choose the day it goes out.");
			else if (request.OutDate > today) Bad("OutDate", "The day cannot be in the future.");
			if (request.DueDate == null) Bad("DueDate", "Choose the day it is due back.");
			else if (request.OutDate != null && request.DueDate < request.OutDate) Bad("DueDate", "On or after the day it goes out.");
			if (assetJob?.Length > CheckoutLimits.AssetJob) Bad("AssetJob", $"At most {CheckoutLimits.AssetJob} characters.");
			if (note?.Length > CheckoutLimits.Note) Bad("Note", $"At most {CheckoutLimits.Note} characters.");
			var person = (await MembersAsync(companyId, cancellationToken)).GetValueOrDefault(request.PersonUserId);
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (person == null || !await access.SeesPersonAsync(reach, person.UserId, cancellationToken)) Bad("PersonUserId", "Choose an active member of your company.");
			if (request.Reminder is { } wanted && !CheckoutReminderLimits.DaysBefore.Contains(wanted.DaysBefore)) Bad("Reminder.DaysBefore", "Choose 1, 2, 3 or 7 days.");
			if (errors.Count > 0) return new(StockOutcome.Invalid, Errors: errors);

			return await StockTransactions.RunAsync<StockResult<CreateCheckoutResultDto>>(repository, async () =>
			{
				StockAssembly? kit = null;
				List<(int ItemId, int Quantity)> parts = [];
				if (request.AssemblyId is { } assemblyId)
				{
					kit = await CheckoutStock.LockAssemblyAsync(repository, companyId, assemblyId, cancellationToken);
					if (kit == null) return (StockOutcome.AssemblyNotFound, false);
					if (kit.ArchivedDate != null) return (StockOutcome.AssemblyArchived, false);
					if (kit.Version != request.AssemblyVersion) return (StockOutcome.AssemblyChanged, false);
					var own = await repository.GetQueryable<StockAssemblyPart>(p => p.AssemblyId == assemblyId).AsNoTracking().ToListAsync(cancellationToken);
					parts = own.OrderBy(p => p.ItemId).Select(p => (p.ItemId, p.Quantity)).ToList();
				}
				else parts = [(request.ItemId!.Value, 1)];

				if (parts.Any(p => (long)p.Quantity * request.Quantity > CheckoutLimits.PartUnits))
					return (StockResult<CreateCheckoutResultDto>.Field("Quantity", $"At most {CheckoutLimits.PartUnits:N0} units of an item at a time."), false);
				// Before the rows that refer to the items: they would otherwise hold a share of the rows that the movement needs alone.
				// A kit of the caller's level, or else the item itself, must be theirs to hand out.
				if (kit != null ? !reach.SeesUnit(kit.OrgUnitId) : !await stock.SeesItemsAsync(companyId, userId, [request.ItemId!.Value], cancellationToken))
					return (kit != null ? StockOutcome.AssemblyNotFound : StockOutcome.StockItemNotFound, false);
				var locked = await CheckoutStock.LockItemsAsync(repository, companyId, parts.Select(p => p.ItemId), cancellationToken);
				if (locked.Count != parts.Count) return (StockOutcome.StockItemNotFound, false);
				var items = await stock.ItemsAsync(companyId, locked, cancellationToken);

				var checkout = new StockCheckout
				{
					CompanyId = companyId, ItemId = request.ItemId, AssemblyId = request.AssemblyId,
					Name = kit?.Name ?? items[parts[0].ItemId].Name, Code = kit?.Code ?? items[parts[0].ItemId].PartNumber,
					Quantity = request.Quantity, PersonUserId = person!.UserId,
					PersonName = person.Name.Length > CheckoutLimits.PersonName ? person.Name[..CheckoutLimits.PersonName] : person.Name,
					OutDate = request.OutDate!.Value, DueDate = request.DueDate!.Value, AssetJob = assetJob, Note = note,
					CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime,
				};
				repository.Create(checkout);
				await repository.SaveAsync(cancellationToken);
				foreach (var (itemId, quantity) in parts) repository.Create(new StockCheckoutPart { CheckoutId = checkout.Id, ItemId = itemId, Quantity = quantity });
				if (request.Reminder is { } reminder)
				{
					repository.Create(new StockCheckoutReminder
					{
						CheckoutId = checkout.Id, CompanyId = companyId, IsOn = reminder.IsOn, DaysBefore = reminder.DaysBefore, PortalUrl = portalUrl,
						ChangedByUserId = userId, ChangedDate = checkout.CreationDate,
					});
				}
				await repository.SaveAsync(cancellationToken);

				var moves = parts.Select(p => new StockMove(p.ItemId, -p.Quantity * request.Quantity, StockMovementType.CheckOut, Source, Reference(checkout.Id))).ToList();
				var moved = await movements.MoveAsync(companyId, userId, moves, cancellationToken);
				if (moved.Outcome == StockOutcome.Done) return (new(StockOutcome.Done, new CreateCheckoutResultDto { Id = checkout.Id }), true);
				var name = items.GetValueOrDefault(moved.ItemId)?.Name ?? "an item";
				var needed = parts.Where(p => p.ItemId == moved.ItemId).Sum(p => (long)p.Quantity * request.Quantity);
				var message = moved.Outcome switch
				{
					StockOutcome.NotEnoughStock => $"Only {moved.OnHand:N0} of {name} on hand; {needed:N0} {(needed == 1 ? "is" : "are")} needed.",
					StockOutcome.ItemNotAdjustable => $"{name} is archived or a service and cannot go out.",
					_ => null,
				};
				return (new StockResult<CreateCheckoutResultDto>(moved.Outcome, Message: message), false);
			}, cancellationToken);
		}

		private static string Reference(int checkoutId) => $"CO-{checkoutId}";

		public async Task<StockResult<CheckoutDto>> ReturnAsync(int companyId, int userId, int id, ReturnCheckoutDto request, CancellationToken cancellationToken)
		{
			if (request.StateId is < StockItemState.NotApplicable or > StockItemState.EndOfLife) return StockResult<CheckoutDto>.Field("StateId", "Choose a condition.");
			if (request.Date is not { } date) return StockResult<CheckoutDto>.Field("Date", "Choose the day it came back.");
			var today = await TodayAsync(companyId, cancellationToken);
			var broken = request.StateId is StockItemState.OutOfService or StockItemState.EndOfLife;

			var result = await StockTransactions.RunAsync<StockResult<CheckoutDto>>(repository, async () =>
			{
				// The row of the check-out first, so that of two returns at once one waits and finds it returned.
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM stock_checkout WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var checkout = await repository.GetQueryable<StockCheckout>(c => c.Id == id && c.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
				if (checkout == null || !await CheckoutStock.Seen(repository, access, await access.ReachAsync(companyId, userId, cancellationToken)).AnyAsync(c => c.Id == id, cancellationToken))
					return (StockOutcome.CheckoutNotFound, false);
				if (checkout.ReturnedDate != null) return (StockOutcome.AlreadyReturned, false);
				if (date < checkout.OutDate || date > today) return (StockResult<CheckoutDto>.Field("Date", "From the day it went out to today."), false);

				var parts = await repository.GetQueryable<StockCheckoutPart>(p => p.CheckoutId == id).AsNoTracking().OrderBy(p => p.ItemId).ToListAsync(cancellationToken);
				var condition = $"Returned {ConditionNames[request.StateId - 1]}";
				var moves = new List<StockMove>();
				foreach (var part in parts)
				{
					var units = part.Quantity * checkout.Quantity;
					moves.Add(new StockMove(part.ItemId, units, StockMovementType.CheckIn, Source, Reference(id), condition));
					// A broken unit comes back and is taken out in the same step, so that nobody can take it.
					if (broken) moves.Add(new StockMove(part.ItemId, -units, StockMovementType.OutOfService, Source, Reference(id), condition));
				}
				var moved = await movements.MoveAsync(companyId, userId, moves, cancellationToken);
				if (moved.Outcome == StockOutcome.Invalid)
					return (new StockResult<CheckoutDto>(StockOutcome.ItemNotAdjustable, Message: $"An item holds at most {StockLimits.Quantity:N0} units; remove some first."), false);
				if (moved.Outcome != StockOutcome.Done) return (moved.Outcome, false);

				checkout.ReturnedDate = date;
				checkout.ReturnStateId = request.StateId;
				checkout.ReturnedByUserId = userId;
				checkout.ReturnRecordedDate = time.GetUtcNow().UtcDateTime;
				await repository.SaveAsync(cancellationToken);
				return (StockOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == StockOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		public async Task<List<CheckoutPersonDto>> PeopleAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var members = await MembersAsync(companyId, cancellationToken);
			var recorded = await Checkouts(reach).GroupBy(c => c.PersonUserId).Select(g => new { UserId = g.Key, Name = g.Max(c => c.PersonName)! }).ToListAsync(cancellationToken);
			if (!reach.IsAll)
			{
				var persons = (await access.PersonIds(reach).ToListAsync(cancellationToken)).ToHashSet();
				recorded = recorded.Where(r => !members.ContainsKey(r.UserId) || persons.Contains(r.UserId)).ToList();
			}
			var offered = reach.IsAll ? members.Values.ToList() : await SeenMembersAsync(reach, members.Values, cancellationToken);
			return offered.Select(m => new CheckoutPersonDto { UserId = m.UserId, Name = m.Name, Role = m.Role })
				.Concat(recorded.Where(r => !members.ContainsKey(r.UserId)).Select(r => new CheckoutPersonDto { UserId = r.UserId, Name = r.Name, Left = true }))
				.OrderBy(p => p.Left).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.UserId).ToList();
		}
	}
}
