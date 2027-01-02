using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Controllers.Contacts.Services;
using api_server.Controllers.migration.Contacts.Dto;
using api_server.SalesManagement;
using db_model.BillingManagement;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.migration.Contacts.Services
{
	/// <summary>
	/// The business side of one company contact: the caller's company is the seller, the contact company the customer. Reads only.
	/// Every method answers NotFound for a company the caller does not see, and for the caller's own company (it is never its own customer).
	/// </summary>
	public interface ICompanyBusinessService
	{
		Task<ContactResult<CompanyQuotePageDto>> QuotesAsync(int ownerCompanyId, int userId, int companyId, CompanyListQuery query, CancellationToken cancellationToken);
		Task<ContactResult<CompanyOrderPageDto>> OrdersAsync(int ownerCompanyId, int userId, int companyId, CompanyListQuery query, CancellationToken cancellationToken);
		Task<ContactResult<CompanyWorkPageDto>> WorkAsync(int ownerCompanyId, int userId, int companyId, CompanyWorkQuery query, CancellationToken cancellationToken);
		Task<ContactResult<CompanyLedgerDto>> LedgerAsync(int ownerCompanyId, int userId, int companyId, CompanyPagingQuery query, CancellationToken cancellationToken);
		Task<ContactResult<CompanyScheduleDto>> ScheduleAsync(int ownerCompanyId, int userId, int companyId, CompanyScheduleQuery query, CancellationToken cancellationToken);
		Task<ContactResult<CompanyPricingDto>> PricingAsync(int ownerCompanyId, int userId, int companyId, CompanyPagingQuery query, CancellationToken cancellationToken);
	}

	public sealed class CompanyBusinessService : ICompanyBusinessService
	{
		private const string Platform = "platform", JobSource = "job", Sales = "sales", Orders = "orders", Jobs = "jobs", Invoices = "invoices";
		private static readonly string[] AllSources = { Platform, JobSource, Sales, Orders, Jobs, Invoices };
		private static readonly string[] QuoteSources = { Platform, JobSource, Sales };
		private static readonly string[] PricingSources = { Platform, JobSource, Sales, Invoices };
		private static readonly string[] SortKeys = { "number", "date", "expiry", "items", "amount", "status" };

		public CompanyBusinessService(IRepository repository, ICompanyPagesService companies, ICompanySettingsService settings, ILedgerService ledger, TimeProvider time)
		{
			mRepository = repository;
			mCompanies = companies;
			mSettings = settings;
			mLedger = ledger;
			mTime = time;
		}

		public async Task<ContactResult<CompanyQuotePageDto>> QuotesAsync(int ownerCompanyId, int userId, int companyId, CompanyListQuery query, CancellationToken cancellationToken)
		{
			if (!await IsCustomerAsync(ownerCompanyId, userId, companyId, cancellationToken)) return ContactResult<CompanyQuotePageDto>.NotFound();
			var problem = ListProblem(query, QuoteSources, "open") ?? PageProblem(query.Page, query.PageSize);
			if (problem != null) return ContactResult<CompanyQuotePageDto>.Invalid(problem);

			var quotes = Quotes(ownerCompanyId, userId, companyId, query);
			if (query.Status == "open") quotes = OpenQuotes(quotes);
			quotes = ByNumber(quotes, query.Search);
			var total = await quotes.CountAsync(cancellationToken);
			var rows = await Sorted(quotes, query).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			return ContactResult<CompanyQuotePageDto>.Ok(new CompanyQuotePageDto { Items = await QuoteRowsAsync(ownerCompanyId, rows, cancellationToken), Total = total });
		}

		public async Task<ContactResult<CompanyOrderPageDto>> OrdersAsync(int ownerCompanyId, int userId, int companyId, CompanyListQuery query, CancellationToken cancellationToken)
		{
			if (!await IsCustomerAsync(ownerCompanyId, userId, companyId, cancellationToken)) return ContactResult<CompanyOrderPageDto>.NotFound();
			var problem = (query.Sort == "expiry" ? "Unknown sort order." : null) ?? ListProblem(query, QuoteSources, null) ?? PageProblem(query.Page, query.PageSize);
			if (problem != null) return ContactResult<CompanyOrderPageDto>.Invalid(problem);

			var orders = ByNumber(OrderDocuments(ownerCompanyId, companyId), query.Search);
			var total = await orders.CountAsync(cancellationToken);
			var rows = await Sorted(orders, query).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			var items = await LineCountsAsync(rows.Select(r => r.Id).ToList(), cancellationToken);
			return ContactResult<CompanyOrderPageDto>.Ok(new CompanyOrderPageDto
			{
				Total = total,
				Items = rows.Select(d => new CompanyOrderDto { Id = d.Id, Number = d.Number, State = OrderState(d.StatusId), IssueDate = d.IssueDate, Items = items.GetValueOrDefault(d.Id), Total = d.Total }).ToList(),
			});
		}

		public async Task<ContactResult<CompanyWorkPageDto>> WorkAsync(int ownerCompanyId, int userId, int companyId, CompanyWorkQuery query, CancellationToken cancellationToken)
		{
			if (!await IsCustomerAsync(ownerCompanyId, userId, companyId, cancellationToken)) return ContactResult<CompanyWorkPageDto>.NotFound();
			var problem = ListProblem(query, AllSources, "active") ?? PageProblem(query.Page, query.PageSize)
				?? (query.Type is null or "" or "quote" or "order" or "job" or "invoice" ? null : "Unknown type.");
			if (problem != null) return ContactResult<CompanyWorkPageDto>.Invalid(problem);

			var active = query.Status == "active";
			// Counts and rows come from the same four queries.
			var quotes = Quotes(ownerCompanyId, userId, companyId, query);
			var orders = Wanted(query, Orders) ? OrderDocuments(ownerCompanyId, companyId) : OrderDocuments(ownerCompanyId, companyId).Where(d => false);
			var invoices = InvoiceDocuments(ownerCompanyId, companyId, query.JobInvoicesOnly);
			if (!Wanted(query, Invoices)) invoices = invoices.Where(d => false);
			var jobs = CustomerJobs(ownerCompanyId, companyId);
			if (!Wanted(query, Jobs)) jobs = jobs.Where(j => false);
			if (active)
			{
				quotes = OpenQuotes(quotes);
				orders = orders.Where(d => d.StatusId == BillingDocumentStatus.Open);
				var owing = BillingBalanceReader.Open(mRepository.GetQueryable<BillingDocument>(), ownerCompanyId).Select(d => d.Id);
				invoices = invoices.Where(d => d.StatusId == BillingDocumentStatus.Draft || owing.Contains(d.Id));
				jobs = jobs.Where(j => j.StepId < JobStep.Invoiced || j.StepId == JobStep.OnHold || j.StepId == JobStep.ReturnVisit);
			}

			var quoteCount = await quotes.CountAsync(cancellationToken);
			var orderCount = await orders.CountAsync(cancellationToken);
			var invoiceCount = await invoices.CountAsync(cancellationToken);
			var jobCount = await jobs.CountAsync(cancellationToken);

			// Each source gives its newest rows up to the end of the page; the page is cut from them together.
			var take = query.Page * query.PageSize;
			var chosen = query.Type;
			bool Show(string type) => string.IsNullOrEmpty(chosen) || chosen == type;
			var today = await TodayAsync(ownerCompanyId, cancellationToken);
			var zone = await mSettings.GetTimeZoneIdAsync(ownerCompanyId, cancellationToken);

			var all = new List<CompanyWorkRowDto>();
			if (Show("quote"))
			{
				var rows = await quotes.OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id).Take(take).ToListAsync(cancellationToken);
				all.AddRange((await QuoteRowsAsync(ownerCompanyId, rows, cancellationToken)).Select(q => new CompanyWorkRowDto
				{
					Type = "quote", Id = q.Id, Number = q.Number, Date = q.IssueDate, Total = q.Total, State = q.State, ContextId = q.ContextId, HasSalesQuote = q.HasSalesQuote,
				}));
			}
			if (Show("order"))
			{
				var rows = await orders.OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id).Take(take).ToListAsync(cancellationToken);
				all.AddRange(rows.Select(d => new CompanyWorkRowDto { Type = "order", Id = d.Id, Number = d.Number, Date = d.IssueDate, Total = d.Total, State = OrderState(d.StatusId), ContextId = d.ContextId }));
			}
			if (Show("job"))
			{
				var rows = await jobs.OrderByDescending(j => j.CreationDate).ThenByDescending(j => j.Id).Take(take).ToListAsync(cancellationToken);
				all.AddRange(rows.Select(j => new CompanyWorkRowDto { Type = "job", Id = j.Id, Number = $"JOB-{j.Number}", Title = j.Title, Date = CompanyToday.DateOf(zone, j.CreationDate), Total = j.Total, State = "", StepId = j.StepId }));
			}
			if (Show("invoice"))
			{
				var rows = await invoices.OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id).Take(take).ToListAsync(cancellationToken);
				all.AddRange(rows.Select(d => new CompanyWorkRowDto
				{
					Type = "invoice", Id = d.Id, Number = d.Number, Date = d.IssueDate, Total = d.Total, ContextId = d.ContextId,
					State = DocumentRules.ShownStatus(d.StatusId, d.Total, d.PaidAmount, d.WrittenOffAmount, d.DueDate, today),
				}));
			}

			return ContactResult<CompanyWorkPageDto>.Ok(new CompanyWorkPageDto
			{
				// A stable order: within one day each source keeps its own.
				Items = all.OrderByDescending(r => r.Date).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList(),
				Total = chosen switch { "quote" => quoteCount, "order" => orderCount, "job" => jobCount, "invoice" => invoiceCount, _ => quoteCount + orderCount + jobCount + invoiceCount },
				Quotes = quoteCount, Orders = orderCount, Jobs = jobCount, Invoices = invoiceCount,
			});
		}

		public async Task<ContactResult<CompanyLedgerDto>> LedgerAsync(int ownerCompanyId, int userId, int companyId, CompanyPagingQuery query, CancellationToken cancellationToken)
		{
			if (!await IsCustomerAsync(ownerCompanyId, userId, companyId, cancellationToken)) return ContactResult<CompanyLedgerDto>.NotFound();
			var problem = PageProblem(query.Page, query.PageSize);
			if (problem != null) return ContactResult<CompanyLedgerDto>.Invalid(problem);

			var lines = await mLedger.LinesAsync(ownerCompanyId, companyId, cancellationToken);
			var balance = lines.Count > 0 ? lines[^1].Balance : 0m;
			lines.Reverse();
			return ContactResult<CompanyLedgerDto>.Ok(new CompanyLedgerDto
			{
				Total = lines.Count,
				Balance = balance,
				Items = lines.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
					.Select(l => new CompanyLedgerLineDto { Date = l.Date, Description = l.Description, InvoiceId = l.InvoiceId, Debit = l.Charge, Credit = l.Credit, Balance = l.Balance }).ToList(),
			});
		}

		public async Task<ContactResult<CompanyScheduleDto>> ScheduleAsync(int ownerCompanyId, int userId, int companyId, CompanyScheduleQuery query, CancellationToken cancellationToken)
		{
			if (!await IsCustomerAsync(ownerCompanyId, userId, companyId, cancellationToken)) return ContactResult<CompanyScheduleDto>.NotFound();
			var view = string.IsNullOrEmpty(query.View) ? "all" : query.View;
			var problem = PageProblem(query.Page, query.PageSize) ?? (view is "all" or "overdue" or "upcoming" or "completed" ? null : "Unknown view.");
			if (problem != null) return ContactResult<CompanyScheduleDto>.Invalid(problem);

			var today = await TodayAsync(ownerCompanyId, cancellationToken);
			var planned = CustomerJobs(ownerCompanyId, companyId).Where(j => j.PlannedDate != null);
			// Not completed: a step before Completed, or on hold or waiting for a return visit; a cancelled job is neither.
			var pending = planned.Where(j => j.StepId < JobStep.Completed || j.StepId == JobStep.OnHold || j.StepId == JobStep.ReturnVisit);
			var overdue = pending.Where(j => j.PlannedDate < today);
			var upcoming = pending.Where(j => j.PlannedDate >= today);
			var completed = planned.Where(j => j.StepId >= JobStep.Completed && j.StepId <= JobStep.Closed);

			var chosen = view switch { "overdue" => overdue, "upcoming" => upcoming, "completed" => completed, _ => planned };
			var ordered = view == "upcoming"
				? chosen.OrderBy(j => j.PlannedDate).ThenBy(j => j.PlannedTime).ThenBy(j => j.Id)
				: chosen.OrderByDescending(j => j.PlannedDate).ThenByDescending(j => j.PlannedTime).ThenByDescending(j => j.Id);
			var rows = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);

			var counts = new
			{
				All = await planned.CountAsync(cancellationToken),
				Overdue = await overdue.CountAsync(cancellationToken),
				Upcoming = await upcoming.CountAsync(cancellationToken),
				Completed = await completed.CountAsync(cancellationToken),
			};
			return ContactResult<CompanyScheduleDto>.Ok(new CompanyScheduleDto
			{
				All = counts.All, Overdue = counts.Overdue, Upcoming = counts.Upcoming, Completed = counts.Completed,
				Total = view switch { "overdue" => counts.Overdue, "upcoming" => counts.Upcoming, "completed" => counts.Completed, _ => counts.All },
				Items = rows.Select(j => new CompanyJobDto
				{
					Id = j.Id, Number = j.Number, Title = j.Title, StepId = j.StepId, PlannedDate = j.PlannedDate!.Value, PlannedTime = j.PlannedTime,
					Overdue = j.PlannedDate < today && (j.StepId < JobStep.Completed || j.StepId == JobStep.OnHold || j.StepId == JobStep.ReturnVisit),
				}).ToList(),
			});
		}

		private sealed class Priced
		{
			public int ProductId { get; set; }
			public int LineId { get; set; }
			public decimal Price { get; set; }
			public int DocumentId { get; set; }
			public string Number { get; set; } = "";
			public DateOnly Date { get; set; }
			public short ContextId { get; set; }
		}

		public async Task<ContactResult<CompanyPricingDto>> PricingAsync(int ownerCompanyId, int userId, int companyId, CompanyPagingQuery query, CancellationToken cancellationToken)
		{
			if (!await IsCustomerAsync(ownerCompanyId, userId, companyId, cancellationToken)) return ContactResult<CompanyPricingDto>.NotFound();
			var problem = PageProblem(query.Page, query.PageSize) ?? SourceProblem(query, PricingSources);
			if (problem != null) return ContactResult<CompanyPricingDto>.Invalid(problem);

			var quoted = PricedLines(Quotes(ownerCompanyId, userId, companyId, query));
			// Void invoices do not count.
			var invoices = InvoiceDocuments(ownerCompanyId, companyId, query.JobInvoicesOnly).Where(d => d.StatusId != BillingDocumentStatus.Void);
			if (!Wanted(query, Invoices)) invoices = invoices.Where(d => false);
			var invoiced = PricedLines(invoices);

			var quoteDays = await quoted.GroupBy(p => p.ProductId).Select(g => new { g.Key, Date = g.Max(p => p.Date) }).ToListAsync(cancellationToken);
			var invoiceDays = await invoiced.GroupBy(p => p.ProductId).Select(g => new { g.Key, Date = g.Max(p => p.Date) }).ToListAsync(cancellationToken);
			var ordered = quoteDays.Concat(invoiceDays).GroupBy(p => p.Key).Select(g => new { ProductId = g.Key, Date = g.Max(p => p.Date) })
				.OrderByDescending(p => p.Date).ThenBy(p => p.ProductId).ToList();
			var ids = ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).Select(p => p.ProductId).ToList();
			var products = await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == ownerCompanyId && ids.Contains(p.Id)).AsNoTracking()
				.Select(p => new { p.Id, p.Name, p.Sku, p.Price }).ToDictionaryAsync(p => p.Id, cancellationToken);

			var items = new List<CompanyPriceDto>();
			foreach (var id in ids)
			{
				if (!products.TryGetValue(id, out var product)) continue;
				var lastQuote = await LastAsync(quoted, id, cancellationToken);
				var lastInvoice = await LastAsync(invoiced, id, cancellationToken);
				var salesQuote = lastQuote != null && await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == lastQuote.DocumentId).AnyAsync(cancellationToken);
				items.Add(new CompanyPriceDto
				{
					ProductId = id, Name = product.Name, Sku = product.Sku, ListPrice = product.Price > 0 ? product.Price : null,
					Quoted = Reference(lastQuote, salesQuote), Invoiced = Reference(lastInvoice, false),
				});
			}
			return ContactResult<CompanyPricingDto>.Ok(new CompanyPricingDto { Items = items, Total = ordered.Count });
		}

		private static CompanyPriceRefDto? Reference(Priced? p, bool hasSalesQuote) =>
			p == null ? null : new CompanyPriceRefDto { DocumentId = p.DocumentId, Number = p.Number, Date = p.Date, Price = p.Price, ContextId = p.ContextId, HasSalesQuote = hasSalesQuote };

		private IQueryable<Priced> PricedLines(IQueryable<BillingDocument> documents) =>
			from l in mRepository.GetQueryable<BillingDocumentLine>()
			join d in documents on l.DocumentId equals d.Id
			where l.ProductId != null
			select new Priced { ProductId = l.ProductId!.Value, LineId = l.Id, Price = l.UnitPrice, DocumentId = d.Id, Number = d.Number, Date = d.IssueDate, ContextId = d.ContextId };

		private static Task<Priced?> LastAsync(IQueryable<Priced> lines, int productId, CancellationToken cancellationToken) =>
			lines.Where(p => p.ProductId == productId).OrderByDescending(p => p.Date).ThenByDescending(p => p.DocumentId).ThenByDescending(p => p.LineId).FirstOrDefaultAsync(cancellationToken)!;

		// ---- shared conditions ----

		private async Task<bool> IsCustomerAsync(int ownerCompanyId, int userId, int companyId, CancellationToken cancellationToken) =>
			companyId != ownerCompanyId && await mCompanies.CanSeeContactCompanyAsync(ownerCompanyId, userId, companyId, cancellationToken);

		private static bool Wanted(CompanySourcesQuery query, string source) => query.Sources.Count == 0 || query.Sources.Contains(source);

		private static string? SourceProblem(CompanySourcesQuery query, string[] allowed) => query.Sources.All(allowed.Contains) ? null : "Unknown source.";

		private static string? PageProblem(int page, int pageSize) =>
			pageSize is < 1 or > 100 ? "A page has 1 to 100 rows." : page is < 1 or > 100_000 ? "There is no such page." : null;

		private static string? ListProblem(CompanyListQuery query, string[] sources, string? status) =>
			SourceProblem(query, sources)
			?? (string.IsNullOrEmpty(query.Status) || query.Status == status ? null : "Unknown status.")
			?? (query.Sort == null || SortKeys.Contains(query.Sort) ? null : "Unknown sort order.");

		/// <summary>The customer's quotes of the wanted sources: platform, job and sales (as Sales sees them).</summary>
		private IQueryable<BillingDocument> Quotes(int ownerCompanyId, int userId, int companyId, CompanySourcesQuery query)
		{
			var platform = Wanted(query, Platform);
			var job = Wanted(query, JobSource);
			var sales = Wanted(query, Sales);
			var salesIds = SalesDocuments.Quotes(mRepository, ownerCompanyId, userId).Select(d => d.Id);
			return mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == ownerCompanyId && d.BuyerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote)
				.Where(d => (platform && d.ContextId == BillingDocumentContext.Platform)
					|| (job && d.ContextId == BillingDocumentContext.Job)
					|| (sales && salesIds.Contains(d.Id)))
				.AsNoTracking();
		}

		private static IQueryable<BillingDocument> OpenQuotes(IQueryable<BillingDocument> quotes) =>
			quotes.Where(d => d.StatusId == BillingDocumentStatus.Draft || d.StatusId == BillingDocumentStatus.Sent);

		private IQueryable<BillingDocument> OrderDocuments(int ownerCompanyId, int companyId) =>
			mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == ownerCompanyId && d.BuyerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Order).AsNoTracking();

		private IQueryable<BillingDocument> InvoiceDocuments(int ownerCompanyId, int companyId, bool jobsOnly)
		{
			var invoices = mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == ownerCompanyId && d.BuyerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Invoice).AsNoTracking();
			return jobsOnly ? invoices.Where(d => d.ContextId == BillingDocumentContext.Job) : invoices;
		}

		private IQueryable<Job> CustomerJobs(int ownerCompanyId, int companyId) =>
			mRepository.GetQueryable<Job>(j => j.CompanyId == ownerCompanyId && j.ContactCompanyId == companyId && j.KindId == JobKind.Customer).AsNoTracking();

		private static IQueryable<BillingDocument> ByNumber(IQueryable<BillingDocument> documents, string? search)
		{
			var text = search?.Trim();
			if (string.IsNullOrEmpty(text)) return documents;
			var like = SalesDocuments.Like(text);
			return documents.Where(d => EF.Functions.ILike(d.Number, like, "\\"));
		}

		private IQueryable<BillingDocument> Sorted(IQueryable<BillingDocument> documents, CompanyListQuery query)
		{
			var down = query.Descending;
			IOrderedQueryable<BillingDocument> By<TKey>(System.Linq.Expressions.Expression<Func<BillingDocument, TKey>> key) => down ? documents.OrderByDescending(key) : documents.OrderBy(key);
			var lines = mRepository.GetQueryable<BillingDocumentLine>();
			var ordered = query.Sort switch
			{
				"number" => By(d => d.Number),
				"expiry" => By(d => d.ExpiryDate),
				"items" => By(d => lines.Count(l => l.DocumentId == d.Id)),
				"amount" => By(d => d.Total),
				"status" => By(d => d.StatusId),
				_ => By(d => d.IssueDate),
			};
			return down ? ordered.ThenByDescending(d => d.Id) : ordered.ThenBy(d => d.Id);
		}

		private async Task<Dictionary<int, int>> LineCountsAsync(List<int> documentIds, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<BillingDocumentLine>(l => documentIds.Contains(l.DocumentId)).GroupBy(l => l.DocumentId)
				.Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

		private async Task<List<CompanyQuoteDto>> QuoteRowsAsync(int ownerCompanyId, List<BillingDocument> rows, CancellationToken cancellationToken)
		{
			var ids = rows.Select(r => r.Id).ToList();
			var items = await LineCountsAsync(ids, cancellationToken);
			var sales = await mRepository.GetQueryable<BillingSalesQuote>(s => ids.Contains(s.DocumentId)).AsNoTracking().ToDictionaryAsync(s => s.DocumentId, s => s.IsWithdrawn, cancellationToken);
			var orders = (await mRepository.GetQueryable<BillingDocument>(o => o.SellerCompanyId == ownerCompanyId && o.DocumentTypeId == BillingDocumentType.Order && o.SourceQuoteId != null && ids.Contains(o.SourceQuoteId.Value))
				.AsNoTracking().Select(o => new { QuoteId = o.SourceQuoteId!.Value, o.StatusId }).ToListAsync(cancellationToken)).GroupBy(o => o.QuoteId).ToDictionary(g => g.Key, g => g.First().StatusId);
			var today = await TodayAsync(ownerCompanyId, cancellationToken);
			return rows.Select(d => new CompanyQuoteDto
			{
				Id = d.Id, Number = d.Number, ContextId = d.ContextId, HasSalesQuote = sales.ContainsKey(d.Id), IssueDate = d.IssueDate, ExpiryDate = d.ExpiryDate, Items = items.GetValueOrDefault(d.Id), Total = d.Total,
				State = DocumentRules.IsExpired(d.StatusId, d.ExpiryDate, today) ? "expired"
					: sales.TryGetValue(d.Id, out var withdrawn) ? SalesStates.Of(d.StatusId, withdrawn, orders.TryGetValue(d.Id, out var order) ? order : null)
					: QuoteState(d.StatusId),
			}).ToList();
		}

		private static string QuoteState(short statusId) => statusId switch
		{
			BillingDocumentStatus.Draft => "draft",
			BillingDocumentStatus.Sent => "sent",
			BillingDocumentStatus.Accepted => "accepted",
			BillingDocumentStatus.Declined => "declined",
			_ => "cancelled",
		};

		private static string OrderState(short statusId) => statusId switch
		{
			BillingDocumentStatus.Open => "open",
			BillingDocumentStatus.Completed => "completed",
			_ => "cancelled",
		};

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);

		private readonly IRepository mRepository;
		private readonly ICompanyPagesService mCompanies;
		private readonly ICompanySettingsService mSettings;
		private readonly ILedgerService mLedger;
		private readonly TimeProvider mTime;
	}
}
