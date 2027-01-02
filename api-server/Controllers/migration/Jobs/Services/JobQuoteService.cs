using System.Globalization;
using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.BillingManagement;
using db_model.AccountManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.Jobs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public interface IJobQuoteService
	{
		Task<JobQuotePageDto> ListAsync(int companyId, string? status, string? search, int page, CancellationToken cancellationToken);
		Task<JobQuoteSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>The first drafts and sent quotes for Home: sent and expired, then drafts, then sent; each in the page's order.</summary>
		Task<List<JobQuoteRowDto>> FirstAsync(int companyId, int count, CancellationToken cancellationToken);
		Task<JobQuoteSettingsDto> SettingsAsync(int companyId, int userId, int? contactUserId, CancellationToken cancellationToken);
		Task<List<JobQuoteJobDto>> JobsAsync(int companyId, int userId, int contactUserId, CancellationToken cancellationToken);
		Task<List<JobQuoteProductDto>> ProductsAsync(int companyId, string? search, CancellationToken cancellationToken);
		Task<JobResult<JobQuoteDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<JobResult<CreatedJobQuoteDto>> CreateAsync(int companyId, int userId, SaveJobQuoteDto request, CancellationToken cancellationToken);
		Task<JobResult<CreatedJobQuoteDto>> SimilarAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<JobResult<CreatedJobQuoteDto>> FromRequestAsync(int companyId, int userId, int requestId, int version, CancellationToken cancellationToken);
		Task<JobResult<JobQuoteDto>> UpdateAsync(int companyId, int userId, int id, UpdateJobQuoteDto request, CancellationToken cancellationToken);
		Task<JobResult<JobQuoteDto>> SendAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken);
		Task<JobResult<JobQuoteDto>> ExpiryAsync(int companyId, int userId, int id, JobQuoteExpiryDto request, CancellationToken cancellationToken);
		Task<JobResult<JobQuoteDto>> AcceptAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken);
		Task<JobResult<JobQuoteDto>> DeclineAsync(int companyId, int userId, int id, DeclineJobQuoteDto request, CancellationToken cancellationToken);
	}

	/// <summary>The quotes a request and a job show. Job quotes only.</summary>
	public static class JobQuoteLinks
	{
		public static IQueryable<BillingDocument> Quotes(IRepository repository, int companyId) => repository.GetQueryable<BillingDocument>(
			d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote && d.ContextId == BillingDocumentContext.Job);

		public static async Task<List<JobQuoteLinkDto>> OfJobAsync(IRepository repository, int companyId, int jobId, CancellationToken cancellationToken) =>
			await Quotes(repository, companyId).Where(d => d.SourceId == jobId).AsNoTracking().OrderByDescending(d => d.Id)
				.Select(d => new JobQuoteLinkDto { Id = d.Id, Number = d.Number, StatusId = d.StatusId }).ToListAsync(cancellationToken);

		public static async Task<Dictionary<int, JobQuoteLinkDto>> NewestOfRequestsAsync(IRepository repository, int companyId, IReadOnlyCollection<int> requestIds, CancellationToken cancellationToken)
		{
			var rows = await (from i in repository.GetQueryable<JobQuoteInfo>(i => i.RequestId != null && requestIds.Contains(i.RequestId.Value)).AsNoTracking()
							  join d in Quotes(repository, companyId).AsNoTracking() on i.DocumentId equals d.Id
							  select new { RequestId = i.RequestId!.Value, d.Id, d.Number, d.StatusId }).ToListAsync(cancellationToken);
			return rows.GroupBy(r => r.RequestId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Id).Select(r => new JobQuoteLinkDto { Id = r.Id, Number = r.Number, StatusId = r.StatusId }).First());
		}
	}

	/// <summary>
	/// Job quotes: billing documents of type Quote and context Job. Every company, the public one included, works the same here.
	/// Locks are taken in one order: quote, then request, then job.
	/// </summary>
	public sealed class JobQuoteService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, TimeProvider time) : IJobQuoteService
	{
		public const int PageSize = 50;
		private const int ExpiryDays = 14;
		private const int Options = 20;
		private const string NoCompanyForContact = "This contact has no company. Add it in Contacts first.";
		private static readonly short[] LinkableSteps = [JobStep.Request, JobStep.Quoted, JobStep.Approved, JobStep.Scheduled];

		private IQueryable<BillingDocument> Quotes(int companyId) => JobQuoteLinks.Quotes(repository, companyId);

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private DateTime Now => time.GetUtcNow().UtcDateTime;

		private void Record(int documentId, short typeId, int userId, string? note = null) =>
			repository.Create(new JobQuoteEvent { DocumentId = documentId, TypeId = typeId, UserId = userId, Date = Now, Note = JobText.Cut(note, JobLimits.Note) });

		private async Task<bool> IsExemptAsync(int companyId, int buyerCompanyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == buyerCompanyId && a.TaxExempt).AsNoTracking().AnyAsync(cancellationToken);

		/// <summary>The tax rate a new quote of this buyer copies.</summary>
		private async Task<(decimal Rate, bool TaxLater)> RateAsync(int companyId, int buyerCompanyId, CancellationToken cancellationToken) =>
			await InvoiceTaxes.QuoteRateAsync(repository, companyId, await IsExemptAsync(companyId, buyerCompanyId, cancellationToken), cancellationToken);

		private sealed class Row
		{
			public BillingDocument Document { get; set; } = default!;
			public JobQuoteInfo Info { get; set; } = default!;
			public string CompanyName { get; set; } = default!;
			public Job? Job { get; set; }
		}

		private IQueryable<Row> Rows(int companyId) =>
			from d in Quotes(companyId).AsNoTracking()
			join i in repository.GetQueryable<JobQuoteInfo>().AsNoTracking() on d.Id equals i.DocumentId
			join c in repository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
			join j0 in repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking() on d.SourceId equals (int?)j0.Id into jobs
			from j in jobs.DefaultIfEmpty()
			select new Row { Document = d, Info = i, CompanyName = c.Name, Job = j };

		private IQueryable<Row> Matching(IQueryable<Row> rows, string? search)
		{
			if (JobText.Clean(search) is not { } text) return rows;
			var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
			// "JOB-1001" or "1001" also finds the job's number.
			var digits = text.StartsWith("JOB-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
			var jobNumber = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
			var people = repository.GetQueryable<User>(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName!, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(u.FirstName + " " + u.LastName, "default"), like, "\\")).Select(u => (int?)u.Id);
			return rows.Where(r => EF.Functions.ILike(EF.Functions.Collate(r.Document.Number, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Info.Title, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.CompanyName, "default"), like, "\\")
				|| (r.Job != null && r.Job.Number == jobNumber)
				|| people.Contains(r.Document.BuyerContactUserId));
		}

		/// <summary>The statuses of a list filter, also the ones behind the summary's figures; null = every quote.</summary>
		private static short[]? StatusesOf(string? status) => status switch
		{
			"draft" => [BillingDocumentStatus.Draft],
			"sent" => [BillingDocumentStatus.Sent],
			"accepted" => [BillingDocumentStatus.Accepted],
			"declined" => [BillingDocumentStatus.Declined],
			"open" => [BillingDocumentStatus.Draft, BillingDocumentStatus.Sent],
			"decided" => [BillingDocumentStatus.Accepted, BillingDocumentStatus.Declined],
			_ => null,
		};

		public async Task<JobQuotePageDto> ListAsync(int companyId, string? status, string? search, int page, CancellationToken cancellationToken)
		{
			var statusIds = StatusesOf(status);
			var rows = Matching(Rows(companyId), search);
			if (statusIds != null) rows = rows.Where(r => statusIds.Contains(r.Document.StatusId));
			var found = await rows.OrderByDescending(r => r.Document.IssueDate).ThenByDescending(r => r.Document.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new JobQuotePageDto
			{
				Items = await ToRowsAsync(companyId, found, await TodayAsync(companyId, cancellationToken), cancellationToken),
				Total = await rows.CountAsync(cancellationToken),
				All = await Quotes(companyId).CountAsync(cancellationToken),
			};
		}

		public async Task<List<JobQuoteRowDto>> FirstAsync(int companyId, int count, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var found = await Rows(companyId)
				.Where(r => r.Document.StatusId == BillingDocumentStatus.Draft || r.Document.StatusId == BillingDocumentStatus.Sent)
				.OrderBy(r => r.Document.StatusId == BillingDocumentStatus.Sent && r.Document.ExpiryDate < today ? 0 : r.Document.StatusId == BillingDocumentStatus.Draft ? 1 : 2)
				.ThenByDescending(r => r.Document.IssueDate).ThenByDescending(r => r.Document.Id).Take(count).ToListAsync(cancellationToken);
			return await ToRowsAsync(companyId, found, today, cancellationToken);
		}

		private async Task<List<JobQuoteRowDto>> ToRowsAsync(int companyId, List<Row> found, DateOnly today, CancellationToken cancellationToken)
		{
			var names = await JobContacts.NamesAsync(repository, found.Select(r => r.Document.BuyerContactUserId!.Value), cancellationToken);
			return found.Select(r => new JobQuoteRowDto
			{
				Id = r.Document.Id, Number = r.Document.Number, JobId = r.Job?.Id, JobNumber = r.Job?.Number,
				ContactName = names.GetValueOrDefault(r.Document.BuyerContactUserId!.Value) ?? "", CompanyName = r.CompanyName, Item = r.Info.Item, Total = r.Document.Total,
				StatusId = r.Document.StatusId, IsExpired = DocumentRules.IsExpired(r.Document.StatusId, r.Document.ExpiryDate, today), ExpiryDate = r.Document.ExpiryDate!.Value,
			}).ToList();
		}

		public async Task<JobQuoteSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			// The list's own rows, so that a figure counts what its filter shows.
			var rows = await Rows(companyId).GroupBy(r => r.Document.StatusId).Select(g => new { g.Key, Count = g.Count(), Value = g.Sum(r => r.Document.Total) }).ToListAsync(cancellationToken);
			int Of(short status) => rows.FirstOrDefault(r => r.Key == status)?.Count ?? 0;
			decimal ValueOf(short status) => rows.FirstOrDefault(r => r.Key == status)?.Value ?? 0m;
			var accepted = Of(BillingDocumentStatus.Accepted);
			var decided = accepted + Of(BillingDocumentStatus.Declined);
			// The rule of DocumentRules.IsExpired, on the rows the list shows.
			var today = await TodayAsync(companyId, cancellationToken);
			var expired = await Rows(companyId).CountAsync(r => r.Document.StatusId == BillingDocumentStatus.Sent && r.Document.ExpiryDate < today, cancellationToken);
			return new JobQuoteSummaryDto
			{
				ExpiredSent = expired,
				All = rows.Sum(r => r.Count), Draft = Of(BillingDocumentStatus.Draft), Sent = Of(BillingDocumentStatus.Sent), Accepted = accepted,
				Declined = Of(BillingDocumentStatus.Declined), OpenValue = StatusesOf("open")!.Sum(ValueOf), SentValue = ValueOf(BillingDocumentStatus.Sent), AcceptedValue = ValueOf(BillingDocumentStatus.Accepted),
				AcceptRate = decided == 0 ? 0 : (int)Math.Round(accepted * 100m / decided, MidpointRounding.AwayFromZero),
			};
		}

		public async Task<JobQuoteSettingsDto> SettingsAsync(int companyId, int userId, int? contactUserId, CancellationToken cancellationToken)
		{
			var (rate, isSet) = await BillingTaxReader.ReadAsync(repository, companyId, cancellationToken);
			var exempt = contactUserId is int contact
				&& (await JobContacts.FindAsync(repository, companyId, userId, contact, cancellationToken))?.CompanyId is int buyer
				&& await IsExemptAsync(companyId, buyer, cancellationToken);
			var started = await InvoiceTaxes.StartedAsync(repository, companyId, cancellationToken);
			return new JobQuoteSettingsDto { TaxLater = started && !exempt, TaxRate = exempt || started ? 0m : rate, IsTaxRateSet = isSet || started, IsExempt = exempt, Today = await TodayAsync(companyId, cancellationToken) };
		}

		public async Task<List<JobQuoteJobDto>> JobsAsync(int companyId, int userId, int contactUserId, CancellationToken cancellationToken)
		{
			var contact = await JobContacts.FindAsync(repository, companyId, userId, contactUserId, cancellationToken);
			if (contact?.CompanyId is not int buyer || buyer == companyId) return [];
			return await repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.KindId == JobKind.Customer && j.ContactCompanyId == buyer && LinkableSteps.Contains(j.StepId))
				.AsNoTracking().OrderByDescending(j => j.Number)
				.Select(j => new JobQuoteJobDto { Id = j.Id, Number = j.Number, Title = j.Title, StepId = j.StepId, Item = j.Item }).ToListAsync(cancellationToken);
		}

		/// <summary>Active one-time products: a job has no monthly lines.</summary>
		private IQueryable<ProductRow> Products(int companyId)
		{
			var unpriced = repository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet);
			return from p in repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId).AsNoTracking()
			join c in repository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
			select new ProductRow { Product = p, CategoryRecurs = c.IsRecurring, PriceNotSet = unpriced.Any(d => d.ProductId == p.Id) };
		}

		private sealed class ProductRow
		{
			public Product Product { get; set; } = default!;
			public bool CategoryRecurs { get; set; }
			public bool PriceNotSet { get; set; }
		}

		private static bool OneTime(ProductRow row) => row.Product.IsActive && !DocumentRules.IsRecurringLine(row.CategoryRecurs, row.Product.Unit);

		public async Task<List<JobQuoteProductDto>> ProductsAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			var rows = Products(companyId).Where(r => r.Product.IsActive && !r.CategoryRecurs && !r.PriceNotSet);
			if (JobText.Clean(search) is { } text)
			{
				var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				rows = rows.Where(r => EF.Functions.ILike(EF.Functions.Collate(r.Product.Name, "default"), like, "\\") || EF.Functions.ILike(EF.Functions.Collate(r.Product.Sku, "default"), like, "\\"));
			}
			// The unit rule of a recurring line is applied in memory, so the query reads them all and is cut after it.
			var found = await rows.OrderBy(r => r.Product.Name).ThenBy(r => r.Product.Id).ToListAsync(cancellationToken);
			return found.Where(OneTime).Take(Options)
				.Select(r => new JobQuoteProductDto { Id = r.Product.Id, Sku = r.Product.Sku, Name = r.Product.Name, Description = r.Product.Description, Unit = r.Product.Unit, Price = r.Product.Price }).ToList();
		}

		public async Task<JobResult<JobQuoteDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var row = await Rows(companyId).Where(r => r.Document.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return JobOutcome.QuoteNotFound;
			var d = row.Document;
			var lines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var events = await repository.GetQueryable<JobQuoteEvent>(e => e.DocumentId == id).AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken);
			var contactId = d.BuyerContactUserId!.Value;
			var names = await JobContacts.NamesAsync(repository, events.Select(e => e.UserId).Append(contactId), cancellationToken);
			var (phone, email) = await JobContacts.ReachAsync(repository, companyId, userId, contactId, cancellationToken);
			var today = await TodayAsync(companyId, cancellationToken);
			var seller = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			var jobHasLines = row.Job != null && await repository.GetQueryable<JobLine>(l => l.JobId == row.Job.Id).AnyAsync(cancellationToken);
			var requestNumber = row.Info.RequestId == null ? null
				: await repository.GetQueryable<JobRequest>(r => r.CompanyId == companyId && r.Id == row.Info.RequestId && !r.IsDeleted).AsNoTracking().Select(r => (int?)r.Number).SingleOrDefaultAsync(cancellationToken);
			return new(JobOutcome.Done, new JobQuoteDto
			{
				Id = d.Id, Number = d.Number, StatusId = d.StatusId, IsExpired = DocumentRules.IsExpired(d.StatusId, d.ExpiryDate, today), Title = row.Info.Title, Item = row.Info.Item,
				ContactUserId = contactId, ContactName = names.GetValueOrDefault(contactId) ?? "", CompanyName = row.CompanyName, Phone = phone, Email = email,
				JobId = row.Job?.Id, JobNumber = row.Job?.Number, JobTitle = row.Job?.Title, JobStepId = row.Job?.StepId, JobHasLines = jobHasLines,
				RequestId = requestNumber == null ? null : row.Info.RequestId, RequestNumber = requestNumber, IssueDate = d.IssueDate, ExpiryDate = d.ExpiryDate!.Value, Today = today,
				SellerName = seller, TaxLater = d.TaxLater, TaxRate = d.TaxRate, Subtotal = d.Subtotal, TaxAmount = d.TaxAmount, Total = d.Total, CustomerNotes = d.CustomerNote, InternalNotes = d.InternalNote,
				Lines = lines.Select(l => new JobQuoteLineDto { ProductId = l.ProductId, Sku = l.Sku, Text = l.Name, Description = l.Description, Quantity = l.Quantity, UnitPrice = l.UnitPrice, Amount = l.LineAmount }).ToList(),
				History = events.Select(e => new JobHistoryDto { TypeId = e.TypeId, Date = e.Date, By = names.GetValueOrDefault(e.UserId), Note = e.Note }).ToList(),
				Version = DocumentRules.VersionOf(d.LatestUpdate),
			});
		}

		/// <summary>The checked form of a create or an edit.</summary>
		private sealed record Form(int ContactUserId, int BuyerCompanyId, int? JobId, string Title, string? Item, DateOnly ExpiryDate, string? CustomerNote, string? InternalNote,
			List<BillingDocumentLine> Lines);

		/// <summary>Checks the whole form at once. <paramref name="current"/> is the quote being edited: what it already holds may stay.</summary>
		private async Task<(Form? Form, Dictionary<string, string[]> Errors)> CheckAsync(int companyId, int userId, SaveJobQuoteDto d, BillingDocument? current,
			IReadOnlyList<BillingDocumentLine> oldLines, DateOnly issueDate, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			string? Text(string field, string? value, int length)
			{
				var text = JobText.Clean(value);
				if (text?.Length > length) Bad(field, $"At most {length:N0} characters.");
				return text;
			}

			var buyer = 0;
			if (current != null && d.ContactUserId == current.BuyerContactUserId) buyer = current.BuyerCompanyId;
			else
			{
				var contact = await JobContacts.FindAsync(repository, companyId, userId, d.ContactUserId, cancellationToken);
				if (contact == null) Bad("ContactUserId", "Choose a person from your contacts.");
				else if (contact.CompanyId == companyId) Bad("ContactUserId", "Company tasks are not quoted.");
				else if (contact.CompanyId == null) Bad("ContactUserId", NoCompanyForContact);
				else buyer = contact.CompanyId.Value;
			}

			Job? job = null;
			if (d.JobId is int jobId)
			{
				job = await repository.GetQueryable<Job>(j => j.Id == jobId && j.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				var unchanged = current != null && current.SourceId == jobId && current.BuyerCompanyId == buyer;
				if (job == null || (!unchanged && (job.KindId != JobKind.Customer || job.ContactCompanyId != buyer || !LinkableSteps.Contains(job.StepId))))
					Bad("JobId", "Choose an open job of this contact's company.");
			}

			var title = Text("Title", d.Title, JobLimits.Title);
			var item = Text("Item", d.Item, JobLimits.Item);
			var notes = Text("CustomerNotes", d.CustomerNotes, QuoteLimits.Notes);
			var internalNotes = Text("InternalNotes", d.InternalNotes, QuoteLimits.Notes);
			var expiry = d.ExpiryDate ?? issueDate.AddDays(ExpiryDays);
			if (expiry.Year > QuoteLimits.LastYear) Bad("ExpiryDate", $"At the latest in {QuoteLimits.LastYear}.");
			else if (expiry < issueDate) Bad("ExpiryDate", "Not before the issue date.");

			var lines = new List<BillingDocumentLine>();
			var asked = d.Lines ?? [];
			if (asked.Count is < 1 or > QuoteLimits.MaxLines) Bad("Lines", $"A quote has 1 to {QuoteLimits.MaxLines} lines.");
			else
			{
				var ids = asked.Where(l => l?.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
				var products = ids.Count == 0 ? [] : (await Products(companyId).Where(r => ids.Contains(r.Product.Id)).ToListAsync(cancellationToken)).ToDictionary(r => r.Product.Id);
				for (var i = 0; i < asked.Count; i++)
				{
					var l = asked[i];
					if (l == null) { Bad($"Lines[{i}].Text", "A line must not be empty."); continue; }
					var text = JobText.Clean(l.Text);
					var description = JobText.Clean(l.Description);
					if (text == null || text.Length > ProductLimits.Name) Bad($"Lines[{i}].Text", $"A text of 1 to {ProductLimits.Name} characters.");
					if (description?.Length > QuoteLimits.LineDescription) Bad($"Lines[{i}].Description", $"At most {QuoteLimits.LineDescription} characters.");
					if (l.Quantity <= 0 || l.Quantity > QuoteLimits.MaxQuantity || decimal.Round(l.Quantity, 2) != l.Quantity) Bad($"Lines[{i}].Quantity", "Above 0, at most 1,000,000, with at most 2 decimals.");
					if (l.UnitPrice < 0 || l.UnitPrice > QuoteLimits.MaxPrice || decimal.Round(l.UnitPrice, 2) != l.UnitPrice) Bad($"Lines[{i}].UnitPrice", "From 0 to 1,000,000.00, with at most 2 decimals.");
					string sku = "", unit = "";
					if (l.ProductId is int productId)
					{
						var kept = oldLines.FirstOrDefault(o => o.ProductId == productId);
						if (kept != null) (sku, unit) = (kept.Sku, kept.Unit);
						else if (products.TryGetValue(productId, out var p) && OneTime(p))
						{
							if (p.PriceNotSet) Bad($"Lines[{i}].ProductId", api_server.BillingManagement.CatalogRules.NoPriceYet);
							else (sku, unit) = (p.Product.Sku, p.Product.Unit);
						}
						else Bad($"Lines[{i}].ProductId", "Choose an active one-time product of your catalog.");
					}
					if (errors.Count > 0) continue;
					lines.Add(new BillingDocumentLine
					{
						Position = i + 1, ProductId = l.ProductId, Sku = sku, Name = text!, Description = description, Unit = unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice,
						LineAmount = DocumentRules.LineAmount(l.Quantity, l.UnitPrice), IsRecurring = false,
					});
				}
				if (lines.Sum(l => l.LineAmount) > JobLimits.Total) Bad("Lines", "The total is too large.");
			}
			if (errors.Count > 0) return (null, errors);
			var shown = title ?? job?.Title ?? lines[0].Name;
			return (new Form(d.ContactUserId, buyer, d.JobId, JobText.Cut(shown, JobLimits.Title)!, item, expiry, notes, internalNotes, lines), errors);
		}

		private static void Total(BillingDocument doc, IReadOnlyCollection<BillingDocumentLine> lines)
		{
			var totals = DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList(), 0m, 0m, doc.TaxRate);
			doc.Subtotal = totals.Subtotal;
			doc.TaxAmount = totals.TaxAmount;
			doc.Total = totals.Total;
		}

		/// <summary>A new draft with its number, info and first history entry. Call inside a transaction.</summary>
		private async Task<BillingDocument> AddAsync(int companyId, int userId, int buyerCompanyId, int contactUserId, int? jobId, int? requestId, string title, string? item,
			DateOnly issueDate, DateOnly expiryDate, (decimal Rate, bool TaxLater) tax, string? customerNote, string? internalNote, List<BillingDocumentLine> lines, string? eventNote,
			CancellationToken cancellationToken)
		{
			var doc = new BillingDocument
			{
				SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Quote, ContextId = BillingDocumentContext.Job, SourceId = jobId,
				Number = await numbers.NextAsync(companyId, BillingDocumentType.Quote, issueDate.Year, cancellationToken), StatusId = BillingDocumentStatus.Draft,
				BuyerCompanyId = buyerCompanyId, BuyerContactUserId = contactUserId, IssueDate = issueDate, ExpiryDate = expiryDate, TaxRate = tax.Rate, TaxLater = tax.TaxLater,
				CustomerNote = customerNote, InternalNote = internalNote, CreatedByUserId = userId, CreationDate = Now, Lines = lines,
			};
			Total(doc, lines);
			repository.Create(doc);
			await repository.SaveAsync(cancellationToken);
			repository.Create(new JobQuoteInfo { DocumentId = doc.Id, Title = title, Item = item, RequestId = requestId });
			Record(doc.Id, JobQuoteEventType.Created, userId, eventNote);
			await repository.SaveAsync(cancellationToken);
			return doc;
		}

		private static JobResult<CreatedJobQuoteDto> Created(BillingDocument doc) => new(JobOutcome.Done, new CreatedJobQuoteDto { Id = doc.Id, Number = doc.Number });

		public async Task<JobResult<CreatedJobQuoteDto>> CreateAsync(int companyId, int userId, SaveJobQuoteDto request, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync<JobResult<CreatedJobQuoteDto>>(repository, async () =>
			{
				var (form, errors) = await CheckAsync(companyId, userId, request, null, [], today, cancellationToken);
				if (form == null) return (new JobResult<CreatedJobQuoteDto>(JobOutcome.Invalid, Errors: errors), false);
				var rate = await RateAsync(companyId, form.BuyerCompanyId, cancellationToken);
				var doc = await AddAsync(companyId, userId, form.BuyerCompanyId, form.ContactUserId, form.JobId, null, form.Title, form.Item, today, form.ExpiryDate, rate,
					form.CustomerNote, form.InternalNote, form.Lines, null, cancellationToken);
				return (Created(doc), true);
			}, cancellationToken);
		}

		public async Task<JobResult<CreatedJobQuoteDto>> SimilarAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync<JobResult<CreatedJobQuoteDto>>(repository, async () =>
			{
				var from = await Quotes(companyId).Where(d => d.Id == id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				if (from == null) return (JobOutcome.QuoteNotFound, false);
				var info = await repository.GetQueryable<JobQuoteInfo>(i => i.DocumentId == id).AsNoTracking().SingleAsync(cancellationToken);
				var lines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
				foreach (var line in lines) (line.Id, line.DocumentId) = (0, 0);
				var rate = await RateAsync(companyId, from.BuyerCompanyId, cancellationToken);
				var doc = await AddAsync(companyId, userId, from.BuyerCompanyId, from.BuyerContactUserId!.Value, null, info.RequestId, info.Title, info.Item, today, today.AddDays(ExpiryDays),
					rate, from.CustomerNote, null, lines, $"From {from.Number}", cancellationToken);
				return (Created(doc), true);
			}, cancellationToken);
		}

		public async Task<JobResult<CreatedJobQuoteDto>> FromRequestAsync(int companyId, int userId, int requestId, int version, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync<JobResult<CreatedJobQuoteDto>>(repository, async () =>
			{
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM job_request WHERE "Id" = {requestId} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var request = await repository.GetQueryable<JobRequest>(r => r.Id == requestId && r.CompanyId == companyId && !r.IsDeleted).SingleOrDefaultAsync(cancellationToken);
				if (request == null) return (JobOutcome.RequestNotFound, false);
				if (await repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.RequestId == requestId).AnyAsync(cancellationToken)
					|| await repository.GetQueryable<JobQuoteInfo>(i => i.RequestId == requestId).AnyAsync(cancellationToken))
					return (JobOutcome.RequestConverted, false);
				if (request.Version != version) return (JobOutcome.RequestChanged, false);
				if (request.IsArchived) return (JobOutcome.RequestArchived, false);
				if (request.ContactCompanyId == companyId) return (new JobResult<CreatedJobQuoteDto>(JobOutcome.RequestStatus, Message: "Company tasks are not quoted."), false);

				var buyer = request.ContactCompanyId;
				if (buyer == null)
				{
					var contact = await JobContacts.FindAsync(repository, companyId, userId, request.ContactUserId, cancellationToken);
					buyer = contact?.CompanyId;
					if (buyer == companyId) return (new JobResult<CreatedJobQuoteDto>(JobOutcome.RequestStatus, Message: "Company tasks are not quoted."), false);
				}
				if (buyer == null) return (JobResult<CreatedJobQuoteDto>.Field("ContactUserId", NoCompanyForContact), false);

				var findings = request.Findings == null ? null : "Assessment findings: " + request.Findings;
				var notes = JobText.Clean(string.Join("\n\n", new[] { request.Notes, findings }.Where(part => part != null)));
				// The request has no prices: the draft starts with one line to fill in.
				var line = new BillingDocumentLine { Position = 1, Sku = "", Unit = "", Name = JobText.Cut(request.Title, ProductLimits.Name)!, Quantity = 1m, UnitPrice = 0m, LineAmount = 0m };
				var rate = await RateAsync(companyId, buyer.Value, cancellationToken);
				var doc = await AddAsync(companyId, userId, buyer.Value, request.ContactUserId, null, requestId, request.Title, request.Item, today, today.AddDays(ExpiryDays), rate,
					JobText.Cut(notes, QuoteLimits.Notes), null, [line], $"From request RQ-{request.Number}", cancellationToken);
				request.Version++;
				repository.Create(new JobRequestEvent { RequestId = requestId, TypeId = JobRequestEventType.Converted, UserId = userId, Date = Now, Note = doc.Number });
				await repository.SaveAsync(cancellationToken);
				return (Created(doc), true);
			}, cancellationToken);
		}

		/// <summary>Locks the quote row and returns it tracked, or null when this company has no such job quote.</summary>
		private async Task<BillingDocument?> LockAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM bill_document WHERE "Id" = {id} AND "SellerCompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await Quotes(companyId).Where(d => d.Id == id).SingleOrDefaultAsync(cancellationToken);
		}

		private async Task<Job?> LockJobAsync(int companyId, int? jobId, CancellationToken cancellationToken)
		{
			if (jobId is not int id) return null;
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM job WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<Job>(j => j.Id == id && j.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
		}

		/// <summary>One step on a quote: lock, 404, status, version, then the step. The answer is the quote as it is now.</summary>
		private async Task<JobResult<JobQuoteDto>> StepAsync(int companyId, int userId, int id, long version, Func<BillingDocument, bool> fits,
			Func<BillingDocument, Task<JobResult<JobQuoteDto>?>> step, CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<JobResult<JobQuoteDto>>(repository, async () =>
			{
				var doc = await LockAsync(companyId, id, cancellationToken);
				if (doc == null) return (JobOutcome.QuoteNotFound, false);
				if (!fits(doc)) return (JobOutcome.QuoteStatus, false);
				if (DocumentRules.VersionOf(doc.LatestUpdate) != version) return (JobOutcome.QuoteChanged, false);
				if (await step(doc) is { } refused) return (refused, false);
				// The version is the document's LatestUpdate, so the row is written even when only its info changed.
				repository.DbContext.Entry(doc).Property(d => d.Total).IsModified = true;
				await repository.SaveAsync(cancellationToken);
				return (JobOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return result.Outcome == JobOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		private static bool IsDraft(BillingDocument d) => d.StatusId == BillingDocumentStatus.Draft;
		private static bool IsSent(BillingDocument d) => d.StatusId == BillingDocumentStatus.Sent;
		private static bool IsOpen(BillingDocument d) => IsDraft(d) || IsSent(d);

		public Task<JobResult<JobQuoteDto>> UpdateAsync(int companyId, int userId, int id, UpdateJobQuoteDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, IsDraft, async doc =>
			{
				var oldLines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().ToListAsync(cancellationToken);
				var (form, errors) = await CheckAsync(companyId, userId, request, doc, oldLines, doc.IssueDate, cancellationToken);
				if (form == null) return new(JobOutcome.Invalid, Errors: errors);
				// A new buyer company copies the rate again; an edit that keeps the company keeps the rate.
				if (form.BuyerCompanyId != doc.BuyerCompanyId)
				{
					(doc.TaxRate, doc.TaxLater) = await RateAsync(companyId, form.BuyerCompanyId, cancellationToken);
					doc.BuyerCompanyId = form.BuyerCompanyId;
				}
				doc.BuyerContactUserId = form.ContactUserId;
				doc.SourceId = form.JobId;
				doc.ExpiryDate = form.ExpiryDate;
				doc.CustomerNote = form.CustomerNote;
				doc.InternalNote = form.InternalNote;
				Total(doc, form.Lines);
				var info = await repository.GetQueryable<JobQuoteInfo>(i => i.DocumentId == id).SingleAsync(cancellationToken);
				info.Title = form.Title;
				info.Item = form.Item;
				// The position index is not deferrable, so the old lines go first.
				await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).ExecuteDeleteAsync(cancellationToken);
				foreach (var line in form.Lines)
				{
					line.DocumentId = id;
					repository.Create(line);
				}
				Record(id, JobQuoteEventType.Edited, userId);
				return null;
			}, cancellationToken);

		public Task<JobResult<JobQuoteDto>> SendAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, version, IsDraft, async doc =>
			{
				doc.StatusId = BillingDocumentStatus.Sent;
				var job = await LockJobAsync(companyId, doc.SourceId, cancellationToken);
				if (job?.StepId == JobStep.Request) JobMoves.Write(repository, job, JobStep.Quoted, userId, Now, null, $"Quote {doc.Number}");
				Record(id, JobQuoteEventType.Sent, userId);
				return null;
			}, cancellationToken);

		public async Task<JobResult<JobQuoteDto>> ExpiryAsync(int companyId, int userId, int id, JobQuoteExpiryDto request, CancellationToken cancellationToken)
		{
			if (request.ExpiryDate is not { } date) return JobResult<JobQuoteDto>.Field("ExpiryDate", "Choose the date.");
			var today = await TodayAsync(companyId, cancellationToken);
			if (date < today) return JobResult<JobQuoteDto>.Field("ExpiryDate", "Today or later.");
			if (date.Year > QuoteLimits.LastYear) return JobResult<JobQuoteDto>.Field("ExpiryDate", $"At the latest in {QuoteLimits.LastYear}.");
			return await StepAsync(companyId, userId, id, request.Version, IsSent, doc =>
			{
				if (date < doc.IssueDate) return Task.FromResult<JobResult<JobQuoteDto>?>(JobResult<JobQuoteDto>.Field("ExpiryDate", "Not before the issue date."));
				doc.ExpiryDate = date;
				Record(id, JobQuoteEventType.NewExpiry, userId, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
				return Task.FromResult<JobResult<JobQuoteDto>?>(null);
			}, cancellationToken);
		}

		public async Task<JobResult<JobQuoteDto>> AcceptAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StepAsync(companyId, userId, id, version, IsOpen, async doc =>
			{
				if (doc.ExpiryDate < today) return JobOutcome.QuoteExpired;
				var info = await repository.GetQueryable<JobQuoteInfo>(i => i.DocumentId == id).AsNoTracking().SingleAsync(cancellationToken);
				JobRequest? request = null;
				if (info.RequestId is int requestId)
				{
					await repository.DbContext.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM job_request WHERE "Id" = {requestId} AND "CompanyId" = {companyId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					request = await repository.GetQueryable<JobRequest>(r => r.Id == requestId && r.CompanyId == companyId && !r.IsDeleted).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				}
				var lines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
				var job = await LockJobAsync(companyId, doc.SourceId, cancellationToken);
				var total = lines.Sum(l => l.LineAmount);

				if (job != null)
				{
					var held = job.StepId is JobStep.OnHold or JobStep.ReturnVisit ? job.HeldFromStepId : null;
					if (job.StepId is JobStep.Invoiced or JobStep.Paid or JobStep.Closed or JobStep.Cancelled || held is JobStep.Invoiced or JobStep.Paid)
						return new(JobOutcome.JobStep, Message: $"JOB-{job.Number} is {JobSteps.Name(job.StepId).ToLowerInvariant()} and cannot take this quote.");
					// The job's contact may have been changed after the quote was written.
					if (job.ContactCompanyId != doc.BuyerCompanyId)
						return new(JobOutcome.JobStep, Message: $"JOB-{job.Number} is now for another company than this quote.");
					await repository.DbContext.Set<JobLine>().Where(l => l.JobId == job.Id).ExecuteDeleteAsync(cancellationToken);
					AddJobLines(job.Id, lines);
					job.Total = total;
					if (job.StepId is JobStep.Request or JobStep.Quoted) JobMoves.Write(repository, job, JobStep.Approved, userId, Now, null, $"Quote {doc.Number} accepted");
					else
					{
						if (held is JobStep.Request or JobStep.Quoted) job.HeldFromStepId = JobStep.Approved;
						job.Version++;
						repository.Create(new JobEvent { JobId = job.Id, TypeId = JobEventType.Edited, UserId = userId, Date = Now, Note = $"Lines from quote {doc.Number}" });
					}
				}
				else
				{
					job = await NewJobAsync(companyId, userId, doc, info, request, lines, total, cancellationToken);
					doc.SourceId = job.Id;
				}
				doc.StatusId = BillingDocumentStatus.Accepted;
				Record(id, JobQuoteEventType.Accepted, userId, $"JOB-{job.Number}");
				return null;
			}, cancellationToken);
		}

		private void AddJobLines(int jobId, IEnumerable<BillingDocumentLine> lines)
		{
			foreach (var l in lines)
				repository.Create(new JobLine
				{
					JobId = jobId, Position = l.Position - 1, Text = JobText.Cut(l.Description == null ? l.Name : $"{l.Name}: {l.Description}", JobLimits.LineText)!,
					Quantity = l.Quantity, Rate = l.UnitPrice, Amount = l.LineAmount,
				});
		}

		/// <summary>The job an accepted quote makes when it names none.</summary>
		private async Task<Job> NewJobAsync(int companyId, int userId, BillingDocument doc, JobQuoteInfo info, JobRequest? request, List<BillingDocumentLine> lines, decimal total,
			CancellationToken cancellationToken)
		{
			var contactId = doc.BuyerContactUserId!.Value;
			var name = (await JobContacts.NamesAsync(repository, [contactId], cancellationToken)).GetValueOrDefault(contactId) ?? "Unnamed";
			var company = await repository.GetQueryable<Company>(c => c.Id == doc.BuyerCompanyId).AsNoTracking().Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
			// The site of the request; otherwise the buyer's only address, else none.
			JobSiteDto? site = request == null ? null
				: new JobSiteDto { Label = request.SiteLabel, Street = request.Street, City = request.City, State = request.State, Zip = request.Zip };
			if (request == null)
			{
				var places = await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == doc.BuyerCompanyId).AsNoTracking().Take(2)
					.Select(l => new JobSiteDto { Label = l.Name, Street = l.Street, City = l.City, State = l.State, Zip = l.Zip }).ToListAsync(cancellationToken);
				if (places.Count == 1) site = places[0];
			}
			var linkRequest = request != null && !await repository.GetQueryable<Job>(j => j.CompanyId == companyId && j.RequestId == request.Id).AnyAsync(cancellationToken);
			var job = new Job
			{
				CompanyId = companyId, Number = await JobNumbers.NextAsync(repository, companyId, JobCounterKind.Job, cancellationToken), KindId = JobKind.Customer, StepId = JobStep.Approved,
				Title = info.Title, ContactUserId = contactId, ContactName = JobText.Cut(name, JobLimits.Name)!, ContactCompanyId = doc.BuyerCompanyId, CompanyName = JobText.Cut(company, JobLimits.Name),
				SiteLabel = JobText.Cut(site?.Label, JobLimits.SiteLabel), Street = JobText.Cut(site?.Street, JobLimits.Street), City = JobText.Cut(site?.City, JobLimits.City),
				State = JobText.Cut(site?.State, JobLimits.State), Zip = JobText.Cut(site?.Zip, JobLimits.Zip), Item = info.Item, Scope = doc.CustomerNote,
				DurationMinutes = await JobDefaults.VisitMinutesAsync(repository, companyId, cancellationToken), Total = total, RequestId = linkRequest ? request!.Id : null, CreatedByUserId = userId, CreationDate = Now,
			};
			repository.Create(job);
			await repository.SaveAsync(cancellationToken);
			AddJobLines(job.Id, lines);
			await JobChecklists.AddEveryVisitAsync(repository, companyId, job.Id, userId, Now, cancellationToken);
			repository.Create(new JobEvent { JobId = job.Id, TypeId = JobEventType.Created, ToStepId = job.StepId, UserId = userId, Date = Now, Note = $"From quote {doc.Number}" });
			return job;
		}

		public Task<JobResult<JobQuoteDto>> DeclineAsync(int companyId, int userId, int id, DeclineJobQuoteDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, IsOpen, async doc =>
			{
				doc.StatusId = BillingDocumentStatus.Declined;
				string? note = null;
				if (request.CancelJob && await LockJobAsync(companyId, doc.SourceId, cancellationToken) is { StepId: JobStep.Request or JobStep.Quoted } job)
				{
					var why = $"Quote {doc.Number} declined";
					JobMoves.Write(repository, job, JobStep.Cancelled, userId, Now, why, why);
					note = $"JOB-{job.Number} cancelled";
				}
				Record(id, JobQuoteEventType.Declined, userId, note);
				return null;
			}, cancellationToken);
	}
}
