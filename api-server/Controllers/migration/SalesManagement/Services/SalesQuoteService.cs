using System.Globalization;
using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using api_server.Jobs;
using api_server.Notifications;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.CustomerNotices;
using db_model.Jobs;
using db_model.Notifications;
using db_model.SalesManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	public enum SalesQuoteOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c>.</summary>
		Invalid,
		/// <summary>404 <c>QuoteNotFound</c>.</summary>
		QuoteNotFound,
		/// <summary>409 <c>QuoteStatus</c>.</summary>
		QuoteStatus,
		/// <summary>409 <c>QuoteChanged</c>.</summary>
		QuoteChanged,
		/// <summary>409 <c>QuoteExpired</c>.</summary>
		QuoteExpired,
		/// <summary>409 <c>QuoteTotalZero</c>.</summary>
		QuoteTotalZero,
		/// <summary>400 <c>NoCompany</c>: Sales is closed for the company.</summary>
		NoCompany,
	}

	public sealed record SalesQuoteResult<T>(SalesQuoteOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null)
	{
		public static implicit operator SalesQuoteResult<T>(SalesQuoteOutcome outcome) => new(outcome);
		public static SalesQuoteResult<T> Field(string field, string message) => new(SalesQuoteOutcome.Invalid, Errors: new Dictionary<string, string[]> { [field] = [message] });
	}

	public interface ISalesQuoteService
	{
		Task<SalesQuotePageDto> ListAsync(int companyId, int userId, SalesQuoteListQuery query, CancellationToken cancellationToken);
		Task<SalesQuoteSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<SalesQuoteSettingsDto> SettingsAsync(int companyId, int userId, int? customerId, CancellationToken cancellationToken);
		Task<SalesQuoteResult<SalesQuoteDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<SalesQuoteResult<CreatedJobQuoteDto>> CreateAsync(int companyId, int userId, SaveSalesQuoteDto request, CancellationToken cancellationToken);
		Task<SalesQuoteResult<SalesQuoteDto>> UpdateAsync(int companyId, int userId, int id, UpdateSalesQuoteDto request, CancellationToken cancellationToken);
		Task<SalesQuoteResult<SalesQuoteDto>> SendAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken);
		Task<SalesQuoteResult<SalesQuoteDto>> ExpiryAsync(int companyId, int userId, int id, SalesQuoteExpiryDto request, CancellationToken cancellationToken);
		Task<SalesQuoteResult<SalesQuoteDto>> AcceptAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken);
		Task<SalesQuoteResult<SalesQuoteDto>> DeclineAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Sales quotes: billing documents of type Quote and context Sales, with a <see cref="SalesDocumentInfo"/> row. A quote is the caller's only when the caller sees its customer.
	/// The rules of lines, tax and steps are those of job quotes. Nothing is emailed by any step.
	/// </summary>
	public sealed class SalesQuoteService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, IInvoicesService invoices, TimeProvider time) : ISalesQuoteService
	{
		public const int PageSize = 50;
		private const int ExpiryDays = 30;

		private IQueryable<BillingDocument> Quotes(int companyId, int userId) => SalesDocuments.Quotes(repository, companyId, userId);

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private DateTime Now => time.GetUtcNow().UtcDateTime;

		private void Record(int documentId, short typeId, int userId, string? note = null) =>
			repository.Create(new SalesQuoteEvent { DocumentId = documentId, TypeId = typeId, UserId = userId, Date = Now, Note = note });

		private async Task<bool> IsExemptAsync(int companyId, int customerId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId && a.CompanyId == customerId && a.TaxExempt).AsNoTracking().AnyAsync(cancellationToken);

		/// <summary>The tax rate a new quote of this customer copies.</summary>
		private async Task<(decimal Rate, bool TaxLater)> RateAsync(int companyId, int customerId, CancellationToken cancellationToken) =>
			await InvoiceTaxes.QuoteRateAsync(repository, companyId, await IsExemptAsync(companyId, customerId, cancellationToken), cancellationToken);

		// ---------------------------------------------------------------- read

		private sealed class Row
		{
			public BillingDocument Document { get; set; } = default!;
			public SalesDocumentInfo Info { get; set; } = default!;
			public string CompanyName { get; set; } = default!;
			public string? OpportunityName { get; set; }
		}

		private IQueryable<Row> Rows(int companyId, int userId) =>
			from d in Quotes(companyId, userId).AsNoTracking()
			join i in repository.GetQueryable<SalesDocumentInfo>().AsNoTracking() on d.Id equals i.DocumentId
			join c in repository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
			join o0 in repository.GetQueryable<Opportunity>(o => o.OwnerCompanyId == companyId).AsNoTracking() on i.OpportunityId equals (int?)o0.Id into os
			from o in os.DefaultIfEmpty()
			select new Row { Document = d, Info = i, CompanyName = c.Name, OpportunityName = o == null ? null : o.Name };

		private IQueryable<Row> Matching(IQueryable<Row> rows, string? search)
		{
			if (JobText.Clean(search) is not { } text) return rows;
			var like = SalesDocuments.Like(text);
			var people = repository.GetQueryable<User>(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName!, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(u.FirstName + " " + u.LastName, "default"), like, "\\")).Select(u => (int?)u.Id);
			return rows.Where(r => EF.Functions.ILike(EF.Functions.Collate(r.Document.Number, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.CompanyName, "default"), like, "\\")
				|| (r.OpportunityName != null && EF.Functions.ILike(EF.Functions.Collate(r.OpportunityName, "default"), like, "\\"))
				|| people.Contains(r.Document.BuyerContactUserId));
		}

		public async Task<SalesQuotePageDto> ListAsync(int companyId, int userId, SalesQuoteListQuery query, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var rows = Matching(Rows(companyId, userId), query.Search);
			rows = query.Status switch
			{
				"open" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Draft && r.Document.ExpiryDate >= today
					|| r.Document.StatusId == BillingDocumentStatus.Sent && r.Document.ExpiryDate >= today),
				"draft" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Draft),
				"sent" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Sent),
				"awaiting" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Sent && r.Document.ExpiryDate >= today),
				"expired" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Sent && r.Document.ExpiryDate < today),
				"accepted" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Accepted),
				"declined" => rows.Where(r => r.Document.StatusId == BillingDocumentStatus.Declined),
				_ => rows,
			};
			var desc = query.Descending;
			var ordered = query.Sort switch
			{
				"number" => desc ? rows.OrderByDescending(r => r.Document.Number) : rows.OrderBy(r => r.Document.Number),
				"customer" => desc ? rows.OrderByDescending(r => r.CompanyName) : rows.OrderBy(r => r.CompanyName),
				"total" => desc ? rows.OrderByDescending(r => r.Document.Total) : rows.OrderBy(r => r.Document.Total),
				"expiry" => desc ? rows.OrderByDescending(r => r.Document.ExpiryDate) : rows.OrderBy(r => r.Document.ExpiryDate),
				_ => desc ? rows.OrderByDescending(r => r.Document.IssueDate) : rows.OrderBy(r => r.Document.IssueDate),
			};
			ordered = desc ? ordered.ThenByDescending(r => r.Document.Id) : ordered.ThenBy(r => r.Document.Id);
			var page = Math.Clamp(query.Page, 1, 1_000_000);
			var found = await ordered.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, found.SelectMany(r => new[] { r.Document.BuyerContactUserId!.Value, r.Info.OwnerUserId }), cancellationToken);
			return new SalesQuotePageDto
			{
				Items = found.Select(r => new SalesQuoteRowDto
				{
					Id = r.Document.Id, Number = r.Document.Number, CompanyName = r.CompanyName, ContactName = names.GetValueOrDefault(r.Document.BuyerContactUserId!.Value) ?? "",
					OpportunityName = r.OpportunityName, OwnerName = names.GetValueOrDefault(r.Info.OwnerUserId) ?? "", Total = r.Document.Total, StatusId = r.Document.StatusId,
					IsExpired = DocumentRules.IsExpired(r.Document.StatusId, r.Document.ExpiryDate, today), IssueDate = r.Document.IssueDate, ExpiryDate = r.Document.ExpiryDate!.Value,
				}).ToList(),
				Total = await rows.CountAsync(cancellationToken),
				PageSize = PageSize,
				All = await Quotes(companyId, userId).CountAsync(cancellationToken),
			};
		}

		public async Task<SalesQuoteSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var groups = await Quotes(companyId, userId).AsNoTracking()
				.GroupBy(d => new { d.StatusId, Expired = d.ExpiryDate < today })
				.Select(g => new { g.Key.StatusId, g.Key.Expired, Count = g.Count(), Value = g.Sum(d => d.Total) }).ToListAsync(cancellationToken);
			var draft = groups.Where(g => g.StatusId == BillingDocumentStatus.Draft && !g.Expired).ToList();
			var sent = groups.Where(g => g.StatusId == BillingDocumentStatus.Sent).ToList();
			var awaiting = sent.Where(g => !g.Expired).ToList();
			var accepted = groups.Where(g => g.StatusId == BillingDocumentStatus.Accepted).ToList();
			var declined = groups.Where(g => g.StatusId == BillingDocumentStatus.Declined).Sum(g => g.Count);
			var acceptedCount = accepted.Sum(g => g.Count);
			var decided = acceptedCount + declined;
			return new SalesQuoteSummaryDto
			{
				All = groups.Sum(g => g.Count),
				Open = draft.Sum(g => g.Count) + awaiting.Sum(g => g.Count), OpenValue = draft.Sum(g => g.Value) + awaiting.Sum(g => g.Value),
				Awaiting = awaiting.Sum(g => g.Count), AwaitingValue = awaiting.Sum(g => g.Value),
				Sent = sent.Sum(g => g.Count), SentValue = sent.Sum(g => g.Value),
				Accepted = acceptedCount, AcceptedValue = accepted.Sum(g => g.Value),
				Declined = declined,
				AcceptRate = decided == 0 ? 0 : (int)Math.Round(acceptedCount * 100m / decided, MidpointRounding.AwayFromZero),
			};
		}

		// ---------------------------------------------------------------- who and what a quote may name

		/// <summary>A company of the caller's Contacts that is not the own one.</summary>
		private async Task<bool> SeesCustomerAsync(int companyId, int userId, int customerId, CancellationToken cancellationToken) =>
			customerId != companyId && await SalesVisibility.Links(repository, companyId, userId).AnyAsync(l => l.ContactCompanyId == customerId, cancellationToken);

		/// <summary>The customer's active people in the caller's Contacts: the rule of an invoice's contact (<c>InvoicesService.ContactOkAsync</c>).</summary>
		private IQueryable<int> ContactIds(int companyId, int userId, int customerId) =>
			from l in repository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == companyId && l.ContactCompanyId == customerId && (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking()
			join u in repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on l.ContactUserId equals u.Id
			select l.ContactUserId;

		/// <summary>The active members who see the customer: its link is company-wide, or private to that member.</summary>
		private async Task<List<int>> OwnerIdsAsync(int companyId, int customerId, CancellationToken cancellationToken)
		{
			var links = await repository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == companyId && c.ContactCompanyId == customerId)
				.AsNoTracking().Select(c => c.OwnerUserId).ToListAsync(cancellationToken);
			if (links.Count == 0) return [];
			var members = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking().Select(m => m.UserId).ToListAsync(cancellationToken);
			if (!links.Contains(null)) members = members.Where(id => links.Contains(id)).ToList();
			return await NoticeWriter.PeopleAsync(repository, companyId, members, cancellationToken);
		}

		private async Task<bool> OwnerOkAsync(int companyId, int ownerUserId, int customerId, CancellationToken cancellationToken) =>
			(await NoticeWriter.PeopleAsync(repository, companyId, [ownerUserId], cancellationToken)).Count > 0
			&& await SalesVisibility.Links(repository, companyId, ownerUserId).AnyAsync(l => l.ContactCompanyId == customerId, cancellationToken);

		public async Task<SalesQuoteSettingsDto> SettingsAsync(int companyId, int userId, int? customerId, CancellationToken cancellationToken)
		{
			var (rate, isSet) = await BillingTaxReader.ReadAsync(repository, companyId, cancellationToken);
			var started = await InvoiceTaxes.StartedAsync(repository, companyId, cancellationToken);
			if (started) rate = 0m;
			var dto = new SalesQuoteSettingsDto
			{
				TaxLater = started, Today = await TodayAsync(companyId, cancellationToken), TaxRate = rate, IsTaxRateSet = isSet || started, Contacts = [], Owners = [], Opportunities = [],
			};
			if (SalesAccess.IsClosed(companyId) || customerId is not int customer || !await SeesCustomerAsync(companyId, userId, customer, cancellationToken)) return dto;
			dto.IsExempt = await IsExemptAsync(companyId, customer, cancellationToken);
			if (dto.IsExempt)
			{
				dto.TaxRate = 0m;
				dto.TaxLater = false;
			}
			var contacts = await ContactIds(companyId, userId, customer).Distinct().ToListAsync(cancellationToken);
			var owners = await OwnerIdsAsync(companyId, customer, cancellationToken);
			var names = await JobContacts.NamesAsync(repository, contacts.Concat(owners), cancellationToken);
			List<SalesOptionDto> Options(IEnumerable<int> ids) => ids.Select(id => new SalesOptionDto { Id = id, Name = names.GetValueOrDefault(id) ?? "" }).OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
			dto.Contacts = Options(contacts);
			dto.Owners = Options(owners);
			dto.Opportunities = await repository.GetQueryable<Opportunity>(o => o.OwnerCompanyId == companyId && o.CompanyId == customer).AsNoTracking()
				.OrderByDescending(o => o.Id).Select(o => new SalesOptionDto { Id = o.Id, Name = o.Name }).ToListAsync(cancellationToken);
			return dto;
		}

		public async Task<SalesQuoteResult<SalesQuoteDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var row = await Rows(companyId, userId).Where(r => r.Document.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return SalesQuoteOutcome.QuoteNotFound;
			var d = row.Document;
			var lines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var events = await repository.GetQueryable<SalesQuoteEvent>(e => e.DocumentId == id).AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken);
			var contactId = d.BuyerContactUserId!.Value;
			var names = await JobContacts.NamesAsync(repository, events.Select(e => e.UserId).Append(contactId).Append(row.Info.OwnerUserId), cancellationToken);
			var (phone, email) = await JobContacts.ReachAsync(repository, companyId, userId, contactId, cancellationToken);
			var today = await TodayAsync(companyId, cancellationToken);
			var seller = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			var invoice = await (from i in repository.GetQueryable<SalesDocumentInfo>(i => i.QuoteId == id).AsNoTracking()
								 join x in SalesDocuments.Invoices(repository, companyId, userId).AsNoTracking() on i.DocumentId equals x.Id
								 select new { x.Id, x.Number, x.StatusId }).FirstOrDefaultAsync(cancellationToken);
			// Accept leaves the invoice a draft when its sales tax needs a person.
			var draftTax = invoice?.StatusId != BillingDocumentStatus.Draft ? null : await InvoiceTaxes.RowAsync(repository, invoice.Id, cancellationToken);
			var draftReason = draftTax == null ? null
				: draftTax.ReasonId == BillingTaxReason.StateUnknown ? "The state for sales tax is not known."
				: draftTax.IsQuoteSilent ? "The quote did not mention sales tax." : null;
			return new(SalesQuoteOutcome.Done, new SalesQuoteDto
			{
				Id = d.Id, Number = d.Number, StatusId = d.StatusId, IsExpired = DocumentRules.IsExpired(d.StatusId, d.ExpiryDate, today), CompanyId = d.BuyerCompanyId, CompanyName = row.CompanyName,
				ContactUserId = contactId, ContactName = names.GetValueOrDefault(contactId) ?? "", Phone = phone, Email = email, OwnerUserId = row.Info.OwnerUserId,
				OwnerName = names.GetValueOrDefault(row.Info.OwnerUserId) ?? "", OpportunityId = row.Info.OpportunityId, OpportunityName = row.OpportunityName,
				IssueDate = d.IssueDate, ExpiryDate = d.ExpiryDate!.Value, Today = today, SellerName = seller, TaxLater = d.TaxLater, TaxRate = d.TaxRate, Subtotal = d.Subtotal, TaxAmount = d.TaxAmount, Total = d.Total,
				CustomerNotes = d.CustomerNote, InternalNotes = d.InternalNote,
				Lines = lines.Select(l => new JobQuoteLineDto { ProductId = l.ProductId, Sku = l.Sku, Text = l.Name, Description = l.Description, Quantity = l.Quantity, UnitPrice = l.UnitPrice, Amount = l.LineAmount }).ToList(),
				History = events.Select(e => new JobHistoryDto { TypeId = e.TypeId, Date = e.Date, By = names.GetValueOrDefault(e.UserId), Note = e.Note }).ToList(),
				InvoiceId = invoice?.Id, InvoiceNumber = invoice?.Number, InvoiceDraftReason = draftReason,
				TaxAtAccept = d.TaxAmount == 0m && await InvoiceTaxes.StartedAsync(repository, companyId, cancellationToken), Version = DocumentRules.VersionOf(d.LatestUpdate),
			});
		}

		// ---------------------------------------------------------------- create and edit

		/// <summary>The checked form of a create or an edit.</summary>
		private sealed record Form(int CustomerId, int ContactUserId, int OwnerUserId, int? OpportunityId, DateOnly ExpiryDate, string? CustomerNote, string? InternalNote,
			List<BillingDocumentLine> Lines);

		private sealed class ProductRow
		{
			public Product Product { get; set; } = default!;
			public bool CategoryRecurs { get; set; }
			public bool PriceNotSet { get; set; }
		}

		/// <summary>Checks the whole form at once. <paramref name="current"/> is the quote being edited: what it already holds may stay.</summary>
		private async Task<(Form? Form, Dictionary<string, string[]> Errors)> CheckAsync(int companyId, int userId, SaveSalesQuoteDto d, BillingDocument? current,
			SalesDocumentInfo? info, IReadOnlyList<BillingDocumentLine> oldLines, DateOnly issueDate, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);

			// No owner named: the caller, as the opportunity form does. The same on create and on edit.
			if (d.OwnerUserId == 0) d.OwnerUserId = userId;
			var sameCustomer = current != null && d.CompanyId == current.BuyerCompanyId;
			var customerOk = sameCustomer || await SeesCustomerAsync(companyId, userId, d.CompanyId, cancellationToken);
			if (!customerOk) Bad("CompanyId", "Choose a company from your contacts.");
			if (customerOk)
			{
				if (!(sameCustomer && d.ContactUserId == current!.BuyerContactUserId) && !await ContactIds(companyId, userId, d.CompanyId).AnyAsync(id => id == d.ContactUserId, cancellationToken))
					Bad("ContactUserId", "Choose a person of this company from your contacts.");
				if (!(sameCustomer && d.OwnerUserId == info!.OwnerUserId) && !await OwnerOkAsync(companyId, d.OwnerUserId, d.CompanyId, cancellationToken))
					Bad("OwnerUserId", "Choose an active member who sees this company.");
				if (d.OpportunityId is int opportunityId && !(sameCustomer && opportunityId == info!.OpportunityId)
					&& !await repository.GetQueryable<Opportunity>(o => o.Id == opportunityId && o.OwnerCompanyId == companyId && o.CompanyId == d.CompanyId).AnyAsync(cancellationToken))
					Bad("OpportunityId", "Choose an opportunity of this company.");
			}

			var notes = JobText.Clean(d.CustomerNotes);
			var internalNotes = JobText.Clean(d.InternalNotes);
			if (notes?.Length > QuoteLimits.Notes) Bad("CustomerNotes", $"At most {QuoteLimits.Notes:N0} characters.");
			if (internalNotes?.Length > QuoteLimits.Notes) Bad("InternalNotes", $"At most {QuoteLimits.Notes:N0} characters.");
			var expiry = d.ExpiryDate ?? issueDate.AddDays(ExpiryDays);
			if (expiry.Year > QuoteLimits.LastYear) Bad("ExpiryDate", $"At the latest in {QuoteLimits.LastYear}.");
			else if (expiry < issueDate) Bad("ExpiryDate", "Not before the issue date.");

			var lines = new List<BillingDocumentLine>();
			var asked = d.Lines ?? [];
			if (asked.Count is < 1 or > QuoteLimits.MaxLines) Bad("Lines", $"A quote has 1 to {QuoteLimits.MaxLines} lines.");
			else
			{
				var ids = asked.Where(l => l?.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
				var unpriced = repository.GetQueryable<BillingProductDetail>(x => x.PriceNotSet);
				var products = ids.Count == 0 ? [] : (await (from p in repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && ids.Contains(p.Id)).AsNoTracking()
															join c in repository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
															select new ProductRow { Product = p, CategoryRecurs = c.IsRecurring, PriceNotSet = unpriced.Any(x => x.ProductId == p.Id) })
					.ToListAsync(cancellationToken)).ToDictionary(r => r.Product.Id);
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
						else if (products.TryGetValue(productId, out var p) && p.Product.IsActive && !DocumentRules.IsRecurringLine(p.CategoryRecurs, p.Product.Unit))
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
			return (new Form(d.CompanyId, d.ContactUserId, d.OwnerUserId, d.OpportunityId, expiry, notes, internalNotes, lines), errors);
		}

		private static void Total(BillingDocument doc, IReadOnlyCollection<BillingDocumentLine> lines)
		{
			var totals = DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, l.Unit)).ToList(), 0m, 0m, doc.TaxRate);
			doc.Subtotal = totals.Subtotal;
			doc.TaxAmount = totals.TaxAmount;
			doc.Total = totals.Total;
		}

		public async Task<SalesQuoteResult<CreatedJobQuoteDto>> CreateAsync(int companyId, int userId, SaveSalesQuoteDto request, CancellationToken cancellationToken)
		{
			if (SalesAccess.IsClosed(companyId)) return SalesQuoteOutcome.NoCompany;
			var today = await TodayAsync(companyId, cancellationToken);
			return await StockTransactions.RunAsync<SalesQuoteResult<CreatedJobQuoteDto>>(repository, async () =>
			{
				var (form, errors) = await CheckAsync(companyId, userId, request, null, null, [], today, cancellationToken);
				if (form == null) return (new SalesQuoteResult<CreatedJobQuoteDto>(SalesQuoteOutcome.Invalid, Errors: errors), false);
				var tax = await RateAsync(companyId, form.CustomerId, cancellationToken);
				var doc = new BillingDocument
				{
					SellerCompanyId = companyId, DocumentTypeId = BillingDocumentType.Quote, ContextId = BillingDocumentContext.Sales,
					Number = await numbers.NextAsync(companyId, BillingDocumentType.Quote, today.Year, cancellationToken), StatusId = BillingDocumentStatus.Draft,
					BuyerCompanyId = form.CustomerId, BuyerContactUserId = form.ContactUserId, IssueDate = today, ExpiryDate = form.ExpiryDate,
					TaxRate = tax.Rate, TaxLater = tax.TaxLater, CustomerNote = form.CustomerNote, InternalNote = form.InternalNote,
					CreatedByUserId = userId, CreationDate = Now, Lines = form.Lines,
				};
				Total(doc, form.Lines);
				repository.Create(doc);
				await repository.SaveAsync(cancellationToken);
				repository.Create(new SalesDocumentInfo { DocumentId = doc.Id, OwnerUserId = form.OwnerUserId, OpportunityId = form.OpportunityId });
				Record(doc.Id, SalesQuoteEventType.Created, userId);
				await repository.SaveAsync(cancellationToken);
				return (new SalesQuoteResult<CreatedJobQuoteDto>(SalesQuoteOutcome.Done, new CreatedJobQuoteDto { Id = doc.Id, Number = doc.Number }), true);
			}, cancellationToken);
		}

		// ---------------------------------------------------------------- steps

		/// <summary>One step on a quote: lock, 404, status, version, then the step. The answer is the quote as it is now.</summary>
		private async Task<SalesQuoteResult<SalesQuoteDto>> StepAsync(int companyId, int userId, int id, long version, Func<BillingDocument, bool> fits,
			Func<BillingDocument, Task<SalesQuoteResult<SalesQuoteDto>?>> step, CancellationToken cancellationToken)
		{
			if (SalesAccess.IsClosed(companyId)) return SalesQuoteOutcome.NoCompany;
			var result = await StockTransactions.RunAsync<SalesQuoteResult<SalesQuoteDto>>(repository, async () =>
			{
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM bill_document WHERE "Id" = {id} AND "SellerCompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var doc = await Quotes(companyId, userId).Where(d => d.Id == id).SingleOrDefaultAsync(cancellationToken);
				if (doc == null) return (SalesQuoteOutcome.QuoteNotFound, false);
				if (!fits(doc)) return (SalesQuoteOutcome.QuoteStatus, false);
				if (DocumentRules.VersionOf(doc.LatestUpdate) != version) return (SalesQuoteOutcome.QuoteChanged, false);
				if (await step(doc) is { } refused) return (refused, false);
				// The version is the document's LatestUpdate, so the row is written even when only its info changed.
				repository.DbContext.Entry(doc).Property(d => d.Total).IsModified = true;
				await repository.SaveAsync(cancellationToken);
				return (SalesQuoteOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return result.Outcome == SalesQuoteOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		private static bool IsDraft(BillingDocument d) => d.StatusId == BillingDocumentStatus.Draft;
		private static bool IsSent(BillingDocument d) => d.StatusId == BillingDocumentStatus.Sent;

		public Task<SalesQuoteResult<SalesQuoteDto>> UpdateAsync(int companyId, int userId, int id, UpdateSalesQuoteDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, IsDraft, async doc =>
			{
				var oldLines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().ToListAsync(cancellationToken);
				var info = await repository.GetQueryable<SalesDocumentInfo>(i => i.DocumentId == id).AsTracking().SingleAsync(cancellationToken);
				var (form, errors) = await CheckAsync(companyId, userId, request, doc, info, oldLines, doc.IssueDate, cancellationToken);
				if (form == null) return new(SalesQuoteOutcome.Invalid, Errors: errors);
				// A new customer copies the rate again; an edit that keeps the customer keeps the rate.
				if (form.CustomerId != doc.BuyerCompanyId)
				{
					(doc.TaxRate, doc.TaxLater) = await RateAsync(companyId, form.CustomerId, cancellationToken);
					doc.BuyerCompanyId = form.CustomerId;
				}
				doc.BuyerContactUserId = form.ContactUserId;
				doc.ExpiryDate = form.ExpiryDate;
				doc.CustomerNote = form.CustomerNote;
				doc.InternalNote = form.InternalNote;
				Total(doc, form.Lines);
				info.OwnerUserId = form.OwnerUserId;
				info.OpportunityId = form.OpportunityId;
				// The position index is not deferrable, so the old lines go first.
				await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).ExecuteDeleteAsync(cancellationToken);
				foreach (var line in form.Lines)
				{
					line.DocumentId = id;
					repository.Create(line);
				}
				Record(id, SalesQuoteEventType.Edited, userId);
				return null;
			}, cancellationToken);

		public Task<SalesQuoteResult<SalesQuoteDto>> SendAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, version, IsDraft, doc =>
			{
				doc.StatusId = BillingDocumentStatus.Sent;
				Record(id, SalesQuoteEventType.Sent, userId);
				return Task.FromResult<SalesQuoteResult<SalesQuoteDto>?>(null);
			}, cancellationToken);

		public async Task<SalesQuoteResult<SalesQuoteDto>> ExpiryAsync(int companyId, int userId, int id, SalesQuoteExpiryDto request, CancellationToken cancellationToken)
		{
			if (SalesAccess.IsClosed(companyId)) return SalesQuoteOutcome.NoCompany;
			if (request.ExpiryDate is not { } date) return SalesQuoteResult<SalesQuoteDto>.Field("ExpiryDate", "Choose the date.");
			var today = await TodayAsync(companyId, cancellationToken);
			if (date < today) return SalesQuoteResult<SalesQuoteDto>.Field("ExpiryDate", "Today or later.");
			if (date.Year > QuoteLimits.LastYear) return SalesQuoteResult<SalesQuoteDto>.Field("ExpiryDate", $"At the latest in {QuoteLimits.LastYear}.");
			return await StepAsync(companyId, userId, id, request.Version, IsSent, doc =>
			{
				if (date < doc.IssueDate) return Task.FromResult<SalesQuoteResult<SalesQuoteDto>?>(SalesQuoteResult<SalesQuoteDto>.Field("ExpiryDate", "Not before the issue date."));
				doc.ExpiryDate = date;
				Record(id, SalesQuoteEventType.NewExpiry, userId, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
				return Task.FromResult<SalesQuoteResult<SalesQuoteDto>?>(null);
			}, cancellationToken);
		}

		public Task<SalesQuoteResult<SalesQuoteDto>> DeclineAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, version, IsSent, doc =>
			{
				doc.StatusId = BillingDocumentStatus.Declined;
				Record(id, SalesQuoteEventType.Declined, userId);
				return Task.FromResult<SalesQuoteResult<SalesQuoteDto>?>(null);
			}, cancellationToken);

		public async Task<SalesQuoteResult<SalesQuoteDto>> AcceptAsync(int companyId, int userId, int id, long version, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			return await StepAsync(companyId, userId, id, version, IsSent, async doc =>
			{
				if (doc.ExpiryDate < today) return SalesQuoteOutcome.QuoteExpired;
				if (doc.Total <= 0) return SalesQuoteOutcome.QuoteTotalZero;
				var info = await repository.GetQueryable<SalesDocumentInfo>(i => i.DocumentId == id).AsNoTracking().SingleAsync(cancellationToken);
				var invoice = await invoices.AddSalesInvoiceAsync(userId, doc, today, Now, cancellationToken);
				repository.Create(new SalesDocumentInfo { DocumentId = invoice.Id, OwnerUserId = info.OwnerUserId, OpportunityId = info.OpportunityId, QuoteId = id });
				doc.StatusId = BillingDocumentStatus.Accepted;
				Record(id, SalesQuoteEventType.Accepted, userId, invoice.Number);
				await NotifyOwnerAsync(doc, info.OwnerUserId, userId, invoice.Number, cancellationToken);
				return null;
			}, cancellationToken);
		}

		/// <summary>Tells the owner, in the bell only; nothing when the owner accepted or no longer is an active member who sees the customer.</summary>
		private async Task NotifyOwnerAsync(BillingDocument quote, int ownerUserId, int userId, string invoiceNumber, CancellationToken cancellationToken)
		{
			if (ownerUserId == userId || !await OwnerOkAsync(quote.SellerCompanyId, ownerUserId, quote.BuyerCompanyId, cancellationToken)) return;
			var customer = await repository.GetQueryable<Company>(c => c.Id == quote.BuyerCompanyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			List<string> lines = [NoticeWriter.Value(customer), $"Total {quote.Total.ToString("N2", CultureInfo.InvariantCulture)}", $"Invoice {invoiceNumber}"];
			await NoticeWriter.AddAsync(repository, quote.SellerCompanyId, NotificationEvent.SalesQuoteAccepted, bellOn: true, emailOn: false, $"Quote {quote.Number} accepted",
				NoticeWriter.Body(lines, lines.Count, "Open quote", $"/contacts/sales/quotes?quote={quote.Id}"), NoticeSeverity.Info, [ownerUserId], Now, cancellationToken);
		}
	}
}
