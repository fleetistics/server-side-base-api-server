using api_server.Inventory;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.BillingManagement
{
	public enum DiscountOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c> with field errors.</summary>
		Invalid,
		/// <summary>404 <c>CodeNotFound</c> (also another company's).</summary>
		CodeNotFound,
		/// <summary>409 <c>CodeChanged</c>.</summary>
		CodeChanged,
		/// <summary>409 <c>CodeTaken</c>.</summary>
		CodeTaken,
		/// <summary>409 <c>CodeLocked</c>: a locked field would change.</summary>
		CodeLocked,
		/// <summary>404 <c>CreditNotFound</c> (also another company's).</summary>
		CreditNotFound,
		/// <summary>409 <c>CreditChanged</c>.</summary>
		CreditChanged,
		/// <summary>409 <c>CreditInUse</c>: something of it is used or set aside.</summary>
		CreditInUse,
	}

	public sealed record DiscountResult<T>(DiscountOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null, string? Code = null)
	{
		public static DiscountResult<T> Ok(T value) => new(DiscountOutcome.Done, value);
		public static DiscountResult<T> Fail(DiscountOutcome outcome) => new(outcome);
		public static DiscountResult<T> Invalid(Dictionary<string, string[]> errors) => new(DiscountOutcome.Invalid, Errors: errors);
	}

	/// <summary>The promotion codes and account credits a company gives its customers.</summary>
	public interface IDiscountsService
	{
		Task<PromotionCodeListDto> ListCodesAsync(int companyId, CancellationToken cancellationToken);
		Task<DiscountResult<PromotionCodeDto>> CreateCodeAsync(int companyId, int userId, PromotionCodeWriteDto request, CancellationToken cancellationToken);
		Task<DiscountResult<PromotionCodeDto>> UpdateCodeAsync(int companyId, int id, PromotionCodeWriteDto request, CancellationToken cancellationToken);
		Task<DiscountResult<PromotionCodeDto>> SetCodeActiveAsync(int companyId, int id, PromotionActiveDto request, CancellationToken cancellationToken);
		Task<List<AccountCreditDto>> ListCreditsAsync(int companyId, CancellationToken cancellationToken);
		Task<DiscountResult<AccountCreditDto>> CreateCreditAsync(int companyId, int userId, AccountCreditCreateDto request, CancellationToken cancellationToken);
		Task<DiscountResult<AccountCreditDto>> VoidCreditAsync(int companyId, int userId, int id, AccountCreditVoidDto request, CancellationToken cancellationToken);
		/// <summary>Accounts of the company's book, whatever their status.</summary>
		Task<CreditAccountListDto> FindAccountsAsync(int companyId, string? search, CancellationToken cancellationToken);
	}

	public sealed class DiscountsService : IDiscountsService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): giving a credit, for its number. The second key is the company id.</summary>
		internal const int CreditLockClass = 0x44435244;

		public DiscountsService(IRepository repository, IDiscountRuleService rules, TimeProvider time)
		{
			mRepository = repository;
			mRules = rules;
			mTime = time;
		}

		public async Task<PromotionCodeListDto> ListCodesAsync(int companyId, CancellationToken cancellationToken)
		{
			var today = await mRules.TodayAsync(companyId, cancellationToken);
			return new PromotionCodeListDto { Today = today, Codes = await CodesAsync(companyId, null, today, cancellationToken) };
		}

		public async Task<DiscountResult<PromotionCodeDto>> CreateCodeAsync(int companyId, int userId, PromotionCodeWriteDto request, CancellationToken cancellationToken)
		{
			var errors = PromotionRules.Check(request);
			if (errors.Count > 0) return DiscountResult<PromotionCodeDto>.Invalid(errors);
			var name = PromotionRules.NormalizeCode(request.Code);
			var sections = request.SectionIds ?? [];
			var row = new BillingPromotionCode { SellerCompanyId = companyId, CreatedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime, IsActive = true };
			try
			{
				var failed = await StockTransactions.RunAsync<DiscountResult<PromotionCodeDto>?>(mRepository, async () =>
				{
					if (await MissingSectionsAsync(companyId, sections, cancellationToken)) return (NoSuchSection(), false);
					if (await TakenAsync(companyId, name, 0, cancellationToken)) return (Taken(name), false);
					row.Id = 0;
					Fill(row, request);
					mRepository.Create(row);
					await mRepository.SaveAsync(cancellationToken);
					foreach (var sectionId in sections) mRepository.Create(new BillingPromotionCodeSection { PromotionCodeId = row.Id, SectionId = sectionId });
					await mRepository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
				if (failed != null) return failed;
			}
			catch (DbUpdateException ex) when (IsCodeTaken(ex))
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return Taken(name);
			}
			return await CodeAsync(companyId, row.Id, cancellationToken);
		}

		public async Task<DiscountResult<PromotionCodeDto>> UpdateCodeAsync(int companyId, int id, PromotionCodeWriteDto request, CancellationToken cancellationToken)
		{
			var errors = PromotionRules.Check(request);
			if (errors.Count > 0) return DiscountResult<PromotionCodeDto>.Invalid(errors);
			var name = PromotionRules.NormalizeCode(request.Code);
			var sections = request.SectionIds ?? [];
			try
			{
				var failed = await StockTransactions.RunAsync<DiscountResult<PromotionCodeDto>?>(mRepository, async () =>
				{
					// The catalog lock comes before the row lock.
					var missing = await MissingSectionsAsync(companyId, sections, cancellationToken);
					var row = await LockCodeAsync(companyId, id, cancellationToken);
					if (row == null) return (DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeNotFound), false);
					if (!SameVersion(request.Version, row.LatestUpdate)) return (DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeChanged), false);
					if (missing) return (NoSuchSection(), false);
					var links = await mRepository.GetQueryable<BillingPromotionCodeSection>(x => x.PromotionCodeId == id).ToListAsync(cancellationToken);
					if (await mRules.LockedCodeIds(companyId).AnyAsync(x => x == id, cancellationToken)
						&& (name != row.Code || request.KindId != row.KindId || request.Value != row.Value || request.AppliesToId != row.AppliesToId
							|| request.OncePerAccount != row.OncePerAccount || !links.Select(l => l.SectionId).ToHashSet().SetEquals(sections)))
						return (DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeLocked), false);
					if (name != row.Code && await TakenAsync(companyId, name, id, cancellationToken)) return (Taken(name), false);
					Fill(row, request);
					foreach (var link in links.Where(l => !sections.Contains(l.SectionId))) mRepository.DbContext.Remove(link);
					foreach (var sectionId in sections.Where(s => links.All(l => l.SectionId != s))) mRepository.Create(new BillingPromotionCodeSection { PromotionCodeId = id, SectionId = sectionId });
					// A change of the sections alone must still move the code's LatestUpdate.
					mRepository.DbContext.Entry(row).Property(c => c.Code).IsModified = true;
					await mRepository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
				if (failed != null) return failed;
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeChanged);
			}
			catch (DbUpdateException ex) when (IsCodeTaken(ex))
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return Taken(name);
			}
			return await CodeAsync(companyId, id, cancellationToken);
		}

		public async Task<DiscountResult<PromotionCodeDto>> SetCodeActiveAsync(int companyId, int id, PromotionActiveDto request, CancellationToken cancellationToken)
		{
			try
			{
				var failed = await StockTransactions.RunAsync<DiscountResult<PromotionCodeDto>?>(mRepository, async () =>
				{
					var row = await LockCodeAsync(companyId, id, cancellationToken);
					if (row == null) return (DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeNotFound), false);
					if (!SameVersion(request.Version, row.LatestUpdate)) return (DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeChanged), false);
					row.IsActive = request.IsActive;
					mRepository.DbContext.Entry(row).Property(c => c.IsActive).IsModified = true;
					await mRepository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
				if (failed != null) return failed;
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return DiscountResult<PromotionCodeDto>.Fail(DiscountOutcome.CodeChanged);
			}
			return await CodeAsync(companyId, id, cancellationToken);
		}

		public Task<List<AccountCreditDto>> ListCreditsAsync(int companyId, CancellationToken cancellationToken) => CreditsAsync(companyId, null, cancellationToken);

		public async Task<DiscountResult<AccountCreditDto>> CreateCreditAsync(int companyId, int userId, AccountCreditCreateDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			if (request.BuyerCompanyId == null) errors["BuyerCompanyId"] = ["Pick an account."];
			if (PromotionRules.CheckAmount(request.Amount) is { } amountProblem) errors["Amount"] = [amountProblem];
			if (PromotionRules.CheckReason(request.Reason) is { } reasonProblem) errors["Reason"] = [reasonProblem];
			if (errors.Count > 0) return DiscountResult<AccountCreditDto>.Invalid(errors);
			var buyerId = request.BuyerCompanyId!.Value;
			var row = new BillingAccountCredit
			{
				SellerCompanyId = companyId, BuyerCompanyId = buyerId, Amount = request.Amount!.Value, Reason = request.Reason!.Trim(), CreatedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			var failed = await StockTransactions.RunAsync<DiscountResult<AccountCreditDto>?>(mRepository, async () =>
			{
				await mRepository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({CreditLockClass}, {companyId})", cancellationToken);
				if (!await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == buyerId).AnyAsync(cancellationToken))
					return (DiscountResult<AccountCreditDto>.Invalid(new() { ["BuyerCompanyId"] = ["That account is not in your accounts."] }), false);
				row.Id = 0;
				row.Number = (await mRepository.GetQueryable<BillingAccountCredit>(c => c.SellerCompanyId == companyId).MaxAsync(c => (int?)c.Number, cancellationToken) ?? 0) + 1;
				mRepository.Create(row);
				await mRepository.SaveAsync(cancellationToken);
				return (null, true);
			}, cancellationToken);
			if (failed != null) return failed;
			return await CreditAsync(companyId, row.Id, cancellationToken);
		}

		public async Task<DiscountResult<AccountCreditDto>> VoidCreditAsync(int companyId, int userId, int id, AccountCreditVoidDto request, CancellationToken cancellationToken)
		{
			if (PromotionRules.CheckReason(request.Reason) is { } problem) return DiscountResult<AccountCreditDto>.Invalid(new() { ["Reason"] = [problem] });
			try
			{
				var failed = await StockTransactions.RunAsync<DiscountResult<AccountCreditDto>?>(mRepository, async () =>
				{
					var row = (await mRepository.DbContext.Set<BillingAccountCredit>()
						.FromSql($"SELECT * FROM bill_account_credit WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
					if (row == null) return (DiscountResult<AccountCreditDto>.Fail(DiscountOutcome.CreditNotFound), false);
					if (!SameVersion(request.Version, row.LatestUpdate) || row.VoidedAt != null) return (DiscountResult<AccountCreditDto>.Fail(DiscountOutcome.CreditChanged), false);
					// Read after the lock, so nothing is taken from the credit while it is voided.
					if (await mRules.CountingEntries(null, await mRules.TodayAsync(companyId, cancellationToken)).AnyAsync(e => e.CreditId == id, cancellationToken)) return (DiscountResult<AccountCreditDto>.Fail(DiscountOutcome.CreditInUse), false);
					row.VoidedAt = mTime.GetUtcNow().UtcDateTime;
					row.VoidedByUserId = userId;
					row.VoidReason = request.Reason!.Trim();
					await mRepository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
				if (failed != null) return failed;
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return DiscountResult<AccountCreditDto>.Fail(DiscountOutcome.CreditChanged);
			}
			return await CreditAsync(companyId, id, cancellationToken);
		}

		public async Task<CreditAccountListDto> FindAccountsAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();
			var rows = from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId).AsNoTracking()
					   join c in mRepository.GetQueryable<Company>().AsNoTracking() on a.CompanyId equals c.Id
					   join i0 in mRepository.GetQueryable<CompanyInfo>().AsNoTracking() on c.Id equals i0.CompanyId into infos
					   from i in infos.DefaultIfEmpty()
					   select new { c.Id, c.Name, Number = string.IsNullOrWhiteSpace(i!.AccountNumber) ? "ORG-" + c.Id.ToString().PadLeft(5, '0') : i.AccountNumber! };
			if (term != null) rows = rows.Where(r => r.Name.ToLower().Contains(term) || r.Number.ToLower().Contains(term));
			var found = await rows.OrderBy(r => r.Name).ThenBy(r => r.Id).Take(DiscountLimits.Accounts + 1).ToListAsync(cancellationToken);
			return new CreditAccountListDto
			{
				Items = found.Take(DiscountLimits.Accounts).Select(r => new CreditAccountDto { CompanyId = r.Id, Name = r.Name, AccountNumber = r.Number }).ToList(),
				HasMore = found.Count > DiscountLimits.Accounts,
			};
		}

		private async Task<DiscountResult<PromotionCodeDto>> CodeAsync(int companyId, int id, CancellationToken cancellationToken) =>
			DiscountResult<PromotionCodeDto>.Ok((await CodesAsync(companyId, id, await mRules.TodayAsync(companyId, cancellationToken), cancellationToken)).Single());

		/// <summary>The company's codes (or the one), newest first. Four queries, none per row.</summary>
		private async Task<List<PromotionCodeDto>> CodesAsync(int companyId, int? id, DateOnly today, CancellationToken cancellationToken)
		{
			var codes = mRepository.GetQueryable<BillingPromotionCode>(c => c.SellerCompanyId == companyId).AsNoTracking();
			if (id is { } one) codes = codes.Where(c => c.Id == one);
			var rows = await codes.OrderByDescending(c => c.Id).ToListAsync(cancellationToken);
			var sections = (await (from x in mRepository.GetQueryable<BillingPromotionCodeSection>().AsNoTracking()
								   join c in codes on x.PromotionCodeId equals c.Id
								   join s in mRepository.GetQueryable<BillingCatalogSection>().AsNoTracking() on x.SectionId equals s.Id
								   orderby s.Position, s.Id
								   select new { x.PromotionCodeId, s.Id, s.Name }).ToListAsync(cancellationToken)).ToLookup(x => x.PromotionCodeId);
			var uses = await mRules.Uses(companyId, null, today).GroupBy(u => u.PromotionCodeId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			var locked = (await mRules.LockedCodeIds(companyId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
			return rows.Select(c => new PromotionCodeDto
			{
				Id = c.Id, Code = c.Code, KindId = c.KindId, Value = c.Value, AppliesToId = c.AppliesToId, StartDate = c.StartDate, EndDate = c.EndDate, MaxUses = c.MaxUses,
				OncePerAccount = c.OncePerAccount, IsActive = c.IsActive, Note = c.Note,
				Sections = sections[c.Id].Select(s => new PromotionSectionDto { Id = s.Id, Name = s.Name }).ToList(),
				Uses = uses.GetValueOrDefault(c.Id), IsLocked = locked.Contains(c.Id), StateId = (short)PromotionRules.State(c.IsActive, c.StartDate, c.EndDate, today),
				Version = ProductRules.Version(c.LatestUpdate),
			}).ToList();
		}

		private async Task<DiscountResult<AccountCreditDto>> CreditAsync(int companyId, int id, CancellationToken cancellationToken) =>
			DiscountResult<AccountCreditDto>.Ok((await CreditsAsync(companyId, id, cancellationToken)).Single());

		/// <summary>The company's credits (or the one), newest first. Three queries, none per row.</summary>
		private async Task<List<AccountCreditDto>> CreditsAsync(int companyId, int? id, CancellationToken cancellationToken)
		{
			var credits = mRepository.GetQueryable<BillingAccountCredit>(c => c.SellerCompanyId == companyId).AsNoTracking();
			if (id is { } one) credits = credits.Where(c => c.Id == one);
			var rows = await (from c in credits
							  join b in mRepository.GetQueryable<Company>().AsNoTracking() on c.BuyerCompanyId equals b.Id
							  orderby c.Number descending
							  select new { Credit = c, AccountName = b.Name }).ToListAsync(cancellationToken);
			var today = await mRules.TodayAsync(companyId, cancellationToken);
			var taken = (await (from e in mRules.CountingEntries(null, today)
								join c in credits on e.CreditId equals c.Id
								group e.Amount by new { e.CreditId, e.KindId } into g
								select new { g.Key.CreditId, g.Key.KindId, Sum = g.Sum() }).ToListAsync(cancellationToken)).ToLookup(t => t.CreditId);
			var userIds = rows.Select(r => r.Credit.CreatedByUserId).Concat(rows.Where(r => r.Credit.VoidedByUserId != null).Select(r => r.Credit.VoidedByUserId!.Value)).Distinct().ToList();
			var people = (await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName }).ToListAsync(cancellationToken))
				.ToDictionary(u => u.Id, u => QuoteRules.PersonName(null, null, u.DisplayName, u.FirstName, u.LastName, u.UserName));
			return rows.Select(r =>
			{
				var c = r.Credit;
				var used = taken[c.Id].Where(t => t.KindId == CreditEntryKind.Used).Sum(t => t.Sum);
				var aside = taken[c.Id].Where(t => t.KindId == CreditEntryKind.SetAside).Sum(t => t.Sum);
				return new AccountCreditDto
				{
					Id = c.Id, Number = PromotionRules.CreditNumber(c.Number), BuyerCompanyId = c.BuyerCompanyId, AccountName = r.AccountName ?? "", Amount = c.Amount, Used = used, SetAside = aside,
					Left = PromotionRules.CreditLeft(c.Amount, c.VoidedAt != null, used + aside), Reason = c.Reason, AuthorName = people.GetValueOrDefault(c.CreatedByUserId),
					CreationDate = DateTime.SpecifyKind(c.CreationDate, DateTimeKind.Utc),
					VoidedAt = c.VoidedAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
					VoidedByName = c.VoidedByUserId is { } by ? people.GetValueOrDefault(by) : null, VoidReason = c.VoidReason,
					Version = ProductRules.Version(c.LatestUpdate),
				};
			}).ToList();
		}

		/// <summary>Whether one of the sections is not the company's. With sections named it first takes the catalog's lock, so none is removed before the save ends.</summary>
		private async Task<bool> MissingSectionsAsync(int companyId, List<int> sections, CancellationToken cancellationToken)
		{
			if (sections.Count == 0) return false;
			await mRepository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({CatalogService.LockClass}, {companyId})", cancellationToken);
			return await mRepository.GetQueryable<BillingCatalogSection>(s => s.SellerCompanyId == companyId && sections.Contains(s.Id)).CountAsync(cancellationToken) != sections.Count;
		}

		private static DiscountResult<PromotionCodeDto> NoSuchSection() => DiscountResult<PromotionCodeDto>.Invalid(new() { ["SectionIds"] = ["Pick sections of your catalog."] });

		private static DiscountResult<PromotionCodeDto> Taken(string code) => new(DiscountOutcome.CodeTaken, Code: code);

		private Task<bool> TakenAsync(int companyId, string code, int exceptId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<BillingPromotionCode>(c => c.SellerCompanyId == companyId && c.Code == code && c.Id != exceptId).AnyAsync(cancellationToken);

		private static bool IsCodeTaken(DbUpdateException exception) =>
			exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UX_bill_promotion_code_code" };

		private static void Fill(BillingPromotionCode row, PromotionCodeWriteDto d)
		{
			row.Code = PromotionRules.NormalizeCode(d.Code);
			row.KindId = d.KindId;
			row.Value = d.Value!.Value;
			row.AppliesToId = d.AppliesToId;
			row.StartDate = d.StartDate!.Value;
			row.EndDate = d.EndDate!.Value;
			row.MaxUses = d.MaxUses is { } max ? (int)max : null;
			row.OncePerAccount = d.OncePerAccount;
			row.Note = string.IsNullOrWhiteSpace(d.Note) ? null : d.Note.Trim();
		}

		/// <summary>The company's code, its row locked until the transaction ends; null when there is none.</summary>
		private async Task<BillingPromotionCode?> LockCodeAsync(int companyId, int id, CancellationToken cancellationToken) =>
			(await mRepository.DbContext.Set<BillingPromotionCode>()
				.FromSql($"SELECT * FROM bill_promotion_code WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();

		private static bool SameVersion(string? version, DateTime latestUpdate) =>
			ProductRules.TryParseVersion(version, out var ticks) && DateTime.SpecifyKind(latestUpdate, DateTimeKind.Utc).Ticks == ticks;

		private readonly IRepository mRepository;
		private readonly IDiscountRuleService mRules;
		private readonly TimeProvider mTime;
	}
}
