using api_server.DemoAccounts;
using api_server.BillingManagement;
using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.Gps;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.AccountManagement
{
	/// <summary>What a call of the account book answered. The controller maps each one to its status and code.</summary>
	public enum CompanyAccountOutcome
	{
		Done,
		/// <summary>The caller's company is not an operator (level SiteOwner). 403 <c>NotSiteOwner</c>.</summary>
		NotSiteOwner,
		/// <summary>400 <c>AccountCompanyNotFound</c>, field CompanyId.</summary>
		AccountCompanyNotFound,
		/// <summary>The company is not of kind Account, or is the caller's own or the public company. 400 <c>NotAnAccountCompany</c>, field CompanyId.</summary>
		NotAnAccountCompany,
		/// <summary>The company is already in the caller's book (also two adds at once). 409 <c>AccountAlreadyExists</c>, field CompanyId.</summary>
		AccountAlreadyExists,
		/// <summary>The company is not in the caller's book. 404 <c>AccountNotFound</c>.</summary>
		AccountNotFound,
		/// <summary>The Version differs from the stored one, or the row changed between load and save. 409 <c>AccountChanged</c>.</summary>
		AccountChanged,
		/// <summary>The company is a demo. 409 <c>DemoCompany</c>, field CompanyId.</summary>
		DemoCompany,
	}

	public sealed record CompanyAccountResult<T>(CompanyAccountOutcome Outcome, T? Value = default)
	{
		public static CompanyAccountResult<T> Ok(T value) => new(CompanyAccountOutcome.Done, value);
		public static CompanyAccountResult<T> Fail(CompanyAccountOutcome outcome) => new(outcome);
	}

	public interface ICompanyAccountsService
	{
		/// <summary>One page of the caller's book with the counts of the whole book. NotSiteOwner on failure.</summary>
		Task<CompanyAccountResult<CompanyAccountListDto>> ListAsync(int callerCompanyId, CompanyAccountListQuery query, CancellationToken cancellationToken);

		/// <summary>Companies of kind Account that are not yet in the caller's book. NotSiteOwner on failure.</summary>
		Task<CompanyAccountResult<CompanyAccountCandidateListDto>> FindCandidatesAsync(int callerCompanyId, CompanyAccountCandidateQuery query, CancellationToken cancellationToken);

		/// <summary>NotSiteOwner, AccountCompanyNotFound, NotAnAccountCompany or AccountAlreadyExists on failure; a failure saves nothing.</summary>
		Task<CompanyAccountResult<CompanyAccountAddedDto>> AddAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken);

		/// <summary>The billing settings of one account of the caller's book, with the token. NotSiteOwner or AccountNotFound on failure.</summary>
		Task<CompanyAccountResult<AccountBillingSettingsDto>> GetBillingSettingsAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken);

		/// <summary>NotSiteOwner, AccountNotFound or AccountChanged on failure; a failure saves nothing.</summary>
		Task<CompanyAccountResult<AccountBillingSettingsDto>> PutBillingSettingsAsync(int callerCompanyId, int companyId, AccountBillingSettingsPutDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The operator's book of customer accounts. Every method first checks, from the database, that the caller's company has level SiteOwner. The reads are deliberately
	/// cross-company (the caller's own book, and the picker over all companies of kind Account); nothing is scoped by org unit. Past due, balance and MRR come from item 15's invoices and recurring charges (BillingBalanceReader); an account is at risk when it has an issued invoice past due.
	/// </summary>
	public sealed class CompanyAccountsService : ICompanyAccountsService
	{
		public CompanyAccountsService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		private sealed class Row
		{
			public int CompanyId { get; set; }
			public string Name { get; set; } = default!;
			public short StatusId { get; set; }
			public string Number { get; set; } = default!;
		}

		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		/// <summary>The companies of the caller's book (account row joined to its company).</summary>
		private IQueryable<Row> Members(int ownerCompanyId) =>
			from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerCompanyId)
			join c in mRepository.GetQueryable<Company>() on a.CompanyId equals c.Id
			select new Row { CompanyId = c.Id, Name = c.Name, StatusId = c.StatusId, Number = "" };

		/// <summary>The book with the account number: CompanyInfo.AccountNumber, or ORG-{id:D5} when null, empty or white space.</summary>
		private IQueryable<Row> Book(int ownerCompanyId) =>
			from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerCompanyId)
			join c in mRepository.GetQueryable<Company>() on a.CompanyId equals c.Id
			join i0 in mRepository.GetQueryable<CompanyInfo>() on c.Id equals i0.CompanyId into infos
			from i in infos.DefaultIfEmpty()
			select new Row { CompanyId = c.Id, Name = c.Name, StatusId = c.StatusId, Number = string.IsNullOrWhiteSpace(i!.AccountNumber) ? "ORG-" + c.Id.ToString().PadLeft(5, '0') : i.AccountNumber! };

		public async Task<CompanyAccountResult<CompanyAccountListDto>> ListAsync(int callerCompanyId, CompanyAccountListQuery query, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return CompanyAccountResult<CompanyAccountListDto>.Fail(CompanyAccountOutcome.NotSiteOwner);

			// Item 15: today in the operator's zone, and the open invoices that are past due (the partial index serves it).
			var zone = await mSettings.GetTimeZoneIdAsync(callerCompanyId, cancellationToken);
			var today = CompanyToday.In(zone, mTime.GetUtcNow(), out _);
			var past = BillingBalanceReader.PastDue(mRepository.GetQueryable<BillingDocument>(), callerCompanyId, today);
			var byStatus = await Members(callerCompanyId).GroupBy(r => r.StatusId).Select(g => new { StatusId = g.Key, N = g.Count() }).ToListAsync(cancellationToken);
			var suspended = byStatus.Where(s => s.StatusId == CompanyStatus.Suspended).Sum(s => s.N);
			var archived = byStatus.Where(s => s.StatusId == CompanyStatus.Archived).Sum(s => s.N);
			var total = byStatus.Sum(s => s.N);
			// At risk = not suspended or archived and at least one open invoice past due; Active excludes them, so Total = Active + AtRisk + Suspended + Archived still holds.
			var atRisk = await Members(callerCompanyId).Where(r => r.StatusId != CompanyStatus.Suspended && r.StatusId != CompanyStatus.Archived && past.Any(d => d.BuyerCompanyId == r.CompanyId)).CountAsync(cancellationToken);
			var counts = new CompanyAccountCountsDto { Total = total, Active = total - suspended - archived - atRisk, AtRisk = atRisk, Suspended = suspended, Archived = archived };

			var filter = query.Status ?? CompanyAccountRules.FilterAll;
			var term = query.Search?.Trim().ToLowerInvariant();
			var hasTerm = !string.IsNullOrEmpty(term);
			var rows = Book(callerCompanyId);
			rows = filter switch
			{
				CompanyAccountRules.FilterActive => rows.Where(r => r.StatusId != CompanyStatus.Suspended && r.StatusId != CompanyStatus.Archived && !past.Any(d => d.BuyerCompanyId == r.CompanyId)),
				CompanyAccountRules.FilterSuspended => rows.Where(r => r.StatusId == CompanyStatus.Suspended),
				CompanyAccountRules.FilterAtRisk => rows.Where(r => r.StatusId != CompanyStatus.Suspended && r.StatusId != CompanyStatus.Archived && past.Any(d => d.BuyerCompanyId == r.CompanyId)),
				_ => rows,
			};
			// strpos on the lower-cased text: literal, so % and _ are ordinary characters.
			if (hasTerm) rows = rows.Where(r => r.Name.ToLower().Contains(term!) || r.Number.ToLower().Contains(term!));

			int matching;
			if (hasTerm) matching = await rows.CountAsync(cancellationToken);
			else matching = filter switch { CompanyAccountRules.FilterActive => counts.Active, CompanyAccountRules.FilterSuspended => counts.Suspended, CompanyAccountRules.FilterAtRisk => counts.AtRisk, _ => counts.Total };

			var ordered = query.Descending ? rows.OrderByDescending(r => r.Name).ThenByDescending(r => r.CompanyId) : rows.OrderBy(r => r.Name).ThenBy(r => r.CompanyId);
			var page = matching == 0 ? [] : await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).AsNoTracking().ToListAsync(cancellationToken);

			var pageIds = page.Select(r => r.CompanyId).ToList();
			var vehicles = await VehiclesAsync(pageIds, cancellationToken);
			var (money, mrr) = await MoneyAsync(callerCompanyId, pageIds, today, cancellationToken);
			var orders = pageIds.Count == 0 ? [] : await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == callerCompanyId && d.DocumentTypeId == BillingDocumentType.Order
					&& d.StatusId != BillingDocumentStatus.Cancelled && pageIds.Contains(d.BuyerCompanyId)).AsNoTracking()
				.GroupBy(d => d.BuyerCompanyId).Select(g => new { CompanyId = g.Key, N = g.Count() }).ToDictionaryAsync(g => g.CompanyId, g => g.N, cancellationToken);
			var since = await CustomerSince.ReadAsync(mRepository, callerCompanyId, zone, pageIds, cancellationToken);
			var terms = pageIds.Count == 0 ? [] : await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == callerCompanyId && pageIds.Contains(a.CompanyId)).AsNoTracking()
														join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on a.PaymentTermId equals t.Id
														select new { a.CompanyId, t.Name }).ToDictionaryAsync(t => t.CompanyId, t => t.Name, cancellationToken);
			var payments = pageIds.Count == 0 ? [] : await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == callerCompanyId && pageIds.Contains(a.CompanyId)).AsNoTracking()
				.ToDictionaryAsync(a => a.CompanyId, cancellationToken);
			return CompanyAccountResult<CompanyAccountListDto>.Ok(new CompanyAccountListDto
			{
				Items = page.Select(r => new CompanyAccountDto
				{
					CompanyId = r.CompanyId, Name = r.Name, AccountNumber = r.Number, Vehicles = vehicles.GetValueOrDefault(r.CompanyId),
					Balance = money.TryGetValue(r.CompanyId, out var m) ? m.Balance : 0m, PastDue = m.PastDue, Mrr = mrr.GetValueOrDefault(r.CompanyId),
					Status = CompanyAccountRules.StatusOf(r.StatusId, m.PastDue),
					Orders = orders.GetValueOrDefault(r.CompanyId), CustomerSince = since.TryGetValue(r.CompanyId, out var day) ? day : null, PaymentTermName = terms.GetValueOrDefault(r.CompanyId),
					PurchaseOrdersAllowed = payments.GetValueOrDefault(r.CompanyId)?.PurchaseOrdersAllowed ?? false, FeeEnabled = payments.GetValueOrDefault(r.CompanyId)?.FeeEnabled ?? false,
					FeeStartMonth = payments.GetValueOrDefault(r.CompanyId)?.FeeStartMonth,
				}).ToList(),
				TotalMatching = matching,
				Page = query.Page,
				PageSize = query.PageSize,
				Counts = counts,
			});
		}

		/// <summary>Item 15: two grouped queries for the ids given, one over the open invoices (balance and past due) and one over the active recurring charges (MRR).</summary>
		private async Task<(Dictionary<int, (decimal Balance, decimal PastDue)> Money, Dictionary<int, decimal> Mrr)> MoneyAsync(int callerCompanyId, List<int> companyIds, DateOnly today, CancellationToken cancellationToken)
		{
			if (companyIds.Count == 0) return ([], []);
			var open = await BillingBalanceReader.Open(mRepository.GetQueryable<BillingDocument>(), callerCompanyId).Where(d => companyIds.Contains(d.BuyerCompanyId)).AsNoTracking()
				.GroupBy(d => d.BuyerCompanyId).Select(g => new { CompanyId = g.Key, Balance = g.Sum(d => d.Total - d.PaidAmount - d.WrittenOffAmount), PastDue = g.Sum(d => d.DueDate < today ? d.Total - d.PaidAmount - d.WrittenOffAmount : 0m) }).ToListAsync(cancellationToken);
			var charges = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == callerCompanyId && companyIds.Contains(c.BuyerCompanyId) && c.StoppedFrom == null).AsNoTracking()
				.GroupBy(c => c.BuyerCompanyId).Select(g => new { CompanyId = g.Key, Mrr = g.Sum(c => c.MonthlyAmount) }).ToListAsync(cancellationToken);
			return (open.ToDictionary(r => r.CompanyId, r => (r.Balance, r.PastDue)), charges.ToDictionary(r => r.CompanyId, r => r.Mrr));
		}

		/// <summary>Active (1) or MobileLogOutInactive (12) devices per company, one grouped query for the ids given.</summary>
		private async Task<Dictionary<int, int>> VehiclesAsync(List<int> companyIds, CancellationToken cancellationToken)
		{
			if (companyIds.Count == 0) return [];
			var rows = await mRepository.GetQueryable<GpsDevice>(g => companyIds.Contains(g.CompanyId) && (g.StatusId == GpsDeviceStatus.Active || g.StatusId == GpsDeviceStatus.MobileLogOutInactive))
				.AsNoTracking().GroupBy(g => g.CompanyId).Select(g => new { CompanyId = g.Key, N = g.Count() }).ToListAsync(cancellationToken);
			return rows.ToDictionary(r => r.CompanyId, r => r.N);
		}

		public async Task<CompanyAccountResult<CompanyAccountCandidateListDto>> FindCandidatesAsync(int callerCompanyId, CompanyAccountCandidateQuery query, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return CompanyAccountResult<CompanyAccountCandidateListDto>.Fail(CompanyAccountOutcome.NotSiteOwner);

			var book = mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == callerCompanyId);
			// A demo company is never offered: it does not count anywhere.
			var demos = DemoCompanies.Ids(mRepository);
			var rows =
				from c in mRepository.GetQueryable<Company>(c => c.KindId == CompanyKind.Account && c.Id != CompanyConsts.PublicCompanyId && c.Id != callerCompanyId)
				where !book.Any(a => a.CompanyId == c.Id) && !demos.Contains(c.Id)
				join i0 in mRepository.GetQueryable<CompanyInfo>() on c.Id equals i0.CompanyId into infos
				from i in infos.DefaultIfEmpty()
				select new Row { CompanyId = c.Id, Name = c.Name, StatusId = c.StatusId, Number = string.IsNullOrWhiteSpace(i!.AccountNumber) ? "ORG-" + c.Id.ToString().PadLeft(5, '0') : i.AccountNumber! };
			var term = query.Search?.Trim().ToLowerInvariant();
			if (!string.IsNullOrEmpty(term)) rows = rows.Where(r => r.Name.ToLower().Contains(term) || r.Number.ToLower().Contains(term));

			var found = await rows.OrderBy(r => r.Name).ThenBy(r => r.CompanyId).Take(query.Limit + 1).AsNoTracking().ToListAsync(cancellationToken);
			return CompanyAccountResult<CompanyAccountCandidateListDto>.Ok(new CompanyAccountCandidateListDto
			{
				Items = found.Take(query.Limit).Select(r => new CompanyAccountCandidateDto { CompanyId = r.CompanyId, Name = r.Name, AccountNumber = r.Number }).ToList(),
				HasMore = found.Count > query.Limit,
			});
		}

		public async Task<CompanyAccountResult<CompanyAccountAddedDto>> AddAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return CompanyAccountResult<CompanyAccountAddedDto>.Fail(CompanyAccountOutcome.NotSiteOwner);

			var company = await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => new { c.Id, c.Name, c.KindId, c.StatusId }).FirstOrDefaultAsync(cancellationToken);
			if (company == null) return CompanyAccountResult<CompanyAccountAddedDto>.Fail(CompanyAccountOutcome.AccountCompanyNotFound);
			if (company.KindId != CompanyKind.Account || company.Id == callerCompanyId || company.Id == CompanyConsts.PublicCompanyId) return CompanyAccountResult<CompanyAccountAddedDto>.Fail(CompanyAccountOutcome.NotAnAccountCompany);

			if (await DemoCompanies.IsDemoAsync(mRepository, companyId, cancellationToken)) return CompanyAccountResult<CompanyAccountAddedDto>.Fail(CompanyAccountOutcome.DemoCompany);

			var db = mRepository.DbContext;
			var outcome = CompanyAccountOutcome.Done;
			var linkState = CompanyAccountRules.LinkCreated;

			// The link comes first, the account row second, in one transaction: a failure of either leaves nothing behind. The block may run again (execution strategy), so its state is reset at the start.
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				outcome = CompanyAccountOutcome.Done;
				linkState = CompanyAccountRules.LinkCreated;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

				// Only when the company has no contact owner yet; ON CONFLICT also covers a link made by another operator a moment ago (one owner per contact company).
				var now = mTime.GetUtcNow().UtcDateTime;
				var linked = await db.Database.ExecuteSqlInterpolatedAsync(
					$"INSERT INTO crm_company_contact (\"OwnerCompanyId\", \"ContactCompanyId\", \"CreationDate\") SELECT {callerCompanyId}, {companyId}, {now} WHERE NOT EXISTS (SELECT 1 FROM crm_company_contact WHERE \"ContactCompanyId\" = {companyId}) ON CONFLICT DO NOTHING", cancellationToken);
				if (linked == 0)
				{
					var linkOwner = await mRepository.GetQueryable<CompanyContact>(x => x.ContactCompanyId == companyId).AsNoTracking().Select(x => x.OwnerCompanyId).FirstOrDefaultAsync(cancellationToken);
					linkState = linkOwner == callerCompanyId ? CompanyAccountRules.LinkAlreadyYours : CompanyAccountRules.LinkOtherCompany;
				}

				// A new account's fee starts with its first signed quote that names it.
				mRepository.Create(new CompanyAccount { OwnerCompanyId = callerCompanyId, CompanyId = companyId, ContactLinkCreated = linked == 1, FeeStartsWithQuote = true });
				try
				{
					await mRepository.SaveAsync(cancellationToken);
				}
				catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && CompanyAccountRules.MapConstraint(pg) is { } mapped)
				{
					// The unique index decided the race. Leaving the block without a commit rolls the link of this attempt back too.
					db.ChangeTracker.Clear();
					outcome = mapped;
					return;
				}
				await transaction.CommitAsync(cancellationToken);
			});
			if (outcome != CompanyAccountOutcome.Done) return CompanyAccountResult<CompanyAccountAddedDto>.Fail(outcome);

			var stored = await mRepository.GetQueryable<CompanyInfo>(i => i.CompanyId == companyId).AsNoTracking().Select(i => i.AccountNumber).FirstOrDefaultAsync(cancellationToken);
			var vehicles = await VehiclesAsync([companyId], cancellationToken);
			return CompanyAccountResult<CompanyAccountAddedDto>.Ok(new CompanyAccountAddedDto
			{
				Account = new CompanyAccountDto { CompanyId = company.Id, Name = company.Name, AccountNumber = CompanyAccountRules.NumberOf(company.Id, stored), Vehicles = vehicles.GetValueOrDefault(company.Id), Balance = 0m, PastDue = 0m, Mrr = 0m, Status = CompanyAccountRules.StatusOf(company.StatusId), FeeEnabled = true },
				ContactLinkCreated = linkState == CompanyAccountRules.LinkCreated,
				ContactLink = linkState,
			});
		}

		public async Task<CompanyAccountResult<AccountBillingSettingsDto>> GetBillingSettingsAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return CompanyAccountResult<AccountBillingSettingsDto>.Fail(CompanyAccountOutcome.NotSiteOwner);
			var dto = await ReadBillingSettingsAsync(callerCompanyId, companyId, cancellationToken);
			return dto == null ? CompanyAccountResult<AccountBillingSettingsDto>.Fail(CompanyAccountOutcome.AccountNotFound) : CompanyAccountResult<AccountBillingSettingsDto>.Ok(dto);
		}

		public async Task<CompanyAccountResult<AccountBillingSettingsDto>> PutBillingSettingsAsync(int callerCompanyId, int companyId, AccountBillingSettingsPutDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return CompanyAccountResult<AccountBillingSettingsDto>.Fail(CompanyAccountOutcome.NotSiteOwner);
			var db = mRepository.DbContext;
			var outcome = CompanyAccountOutcome.Done;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					outcome = CompanyAccountOutcome.Done;
					// The 404 comes first, then the version. The row is tracked; its LatestUpdate is the concurrency token, so a save over a newer row throws.
					var row = await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == callerCompanyId && a.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
					if (row == null) { outcome = CompanyAccountOutcome.AccountNotFound; return; }
					if (request.Version != api_server.BillingManagement.DocumentRules.VersionOf(row.LatestUpdate)) { outcome = CompanyAccountOutcome.AccountChanged; return; }
					row.TaxExempt = request.TaxExempt;
					row.DiscountPercent = request.DiscountPercent;
					row.PaymentTermId = request.PaymentTermId;
					// Unchanged values issue no UPDATE, so the Version does not move.
					await mRepository.SaveAsync(cancellationToken);
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return CompanyAccountResult<AccountBillingSettingsDto>.Fail(CompanyAccountOutcome.AccountChanged);
			}
			db.ChangeTracker.Clear();
			if (outcome != CompanyAccountOutcome.Done) return CompanyAccountResult<AccountBillingSettingsDto>.Fail(outcome);
			return CompanyAccountResult<AccountBillingSettingsDto>.Ok((await ReadBillingSettingsAsync(callerCompanyId, companyId, cancellationToken))!);
		}

		/// <summary>Two queries: the book row with the company name (no tracking), the terms list.</summary>
		private async Task<AccountBillingSettingsDto?> ReadBillingSettingsAsync(int ownerCompanyId, int companyId, CancellationToken cancellationToken)
		{
			var row = await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerCompanyId && a.CompanyId == companyId).AsNoTracking()
							 join c in mRepository.GetQueryable<Company>().AsNoTracking() on a.CompanyId equals c.Id
							 select new { a.CompanyId, c.Name, a.TaxExempt, a.DiscountPercent, a.PaymentTermId, a.LatestUpdate }).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return null;
			var terms = await mRepository.GetQueryable<db_model.BillingManagement.BillingPaymentTerm>().AsNoTracking().OrderBy(t => t.Id)
				.Select(t => new api_server.BillingManagement.OrderLookupItemDto { Id = t.Id, Name = t.Name }).ToListAsync(cancellationToken);
			// Read only once the company is known to be in the caller's book (the row above).
			var contact = await api_server.BillingManagement.BuyerContactReader.ViewAsync(mRepository, companyId, cancellationToken);
			return new AccountBillingSettingsDto
			{
				CompanyId = row.CompanyId, Name = row.Name, TaxExempt = row.TaxExempt, DiscountPercent = row.DiscountPercent, PaymentTermId = row.PaymentTermId, PaymentTerms = terms,
				Version = api_server.BillingManagement.DocumentRules.VersionOf(row.LatestUpdate), BillingContact = contact,
			};
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
