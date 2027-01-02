using api_server.CompanySettings;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPurchasesService
	{
		/// <summary>Whether the caller's company is a seller, and the sellers it buys from (also when the caller's company is suspended or archived).</summary>
		Task<PurchaseContextDto> GetContextAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The caller's visible quotes, newest first, with the KPI counts.</summary>
		Task<PurchaseQuoteListDto> ListQuotesAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken);

		/// <summary>QuoteNotFound on failure (also another buyer's quote and a draft that is not the buyer's own request).</summary>
		Task<PurchaseResult<PurchaseQuoteDto>> GetQuoteAsync(int companyId, int id, CancellationToken cancellationToken);

		Task<PurchaseOrderListDto> ListOrdersAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken);

		/// <summary>OrderNotFound on failure.</summary>
		Task<PurchaseResult<PurchaseOrderDto>> GetOrderAsync(int companyId, int id, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The buyer's view of quotes and orders. Every query starts from <c>BuyerCompanyId</c> = the caller (index IX_bill_document_BuyerCompanyId) and the visibility predicate of <see cref="PurchaseRules"/>;
	/// a document of another buyer answers as a missing one. The DTOs are the buyer's own and carry only what the print view shows. Each seller's own calendar day (its time zone) decides expiry and the year of Spend YTD.
	/// Read only: no write, no background work.
	/// </summary>
	public sealed class PurchasesService : IPurchasesService
	{
		public PurchasesService(IRepository repository, ICompanySettingsService settings, TimeProvider time, IPurchaseInvoicesService invoices)
		{
			mInvoices = invoices;
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		private IQueryable<BillingDocument> Documents() => mRepository.GetQueryable<BillingDocument>().AsNoTracking();

		/// <summary>The seller's today, one zone read per distinct seller.</summary>
		private async Task<Dictionary<int, (string Zone, DateOnly Today)>> ZonesAsync(IEnumerable<int> sellerIds, CancellationToken cancellationToken)
		{
			var result = new Dictionary<int, (string, DateOnly)>();
			var now = mTime.GetUtcNow();
			foreach (var id in sellerIds.Distinct())
			{
				var zone = await mSettings.GetTimeZoneIdAsync(id, cancellationToken);
				result[id] = (zone, CompanyToday.In(zone, now, out _));
			}
			return result;
		}

		public async Task<PurchaseContextDto> GetContextAsync(int companyId, CancellationToken cancellationToken)
		{
			// Query 1: is the company a seller. Query 2: its book rows with the seller's name.
			var isSeller = await mRepository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == companyId).AsNoTracking().AnyAsync(cancellationToken);
			var sellers = await (from a in mRepository.GetQueryable<CompanyAccount>(a => a.CompanyId == companyId).AsNoTracking()
								 join s in mRepository.GetQueryable<Company>().AsNoTracking() on a.OwnerCompanyId equals s.Id
								 orderby a.Id
								 select new PurchaseSellerDto { CompanyId = s.Id, Name = s.Name }).ToListAsync(cancellationToken);
			return new PurchaseContextDto { IsSeller = isSeller, Sellers = sellers };
		}

		private sealed class QuoteRow
		{
			public int Id { get; set; }
			public string Number { get; set; } = default!;
			public short StatusId { get; set; }
			public int SellerCompanyId { get; set; }
			public string SellerName { get; set; } = default!;
			public DateOnly IssueDate { get; set; }
			public DateOnly? ExpiryDate { get; set; }
			public decimal Total { get; set; }
			public decimal RecurringMonthly { get; set; }
			public int? OrderId { get; set; }
			public string? OrderNumber { get; set; }
			public bool IsSales { get; set; }
			public bool IsWithdrawn { get; set; }
			public int? SupplierContactUserId { get; set; }
		}

		/// <summary>The lines of the given documents as list items, read at once.</summary>
		private async Task<ILookup<int, PurchaseItemDto>> ItemsAsync(List<int> documentIds, CancellationToken cancellationToken) =>
			(await mRepository.GetQueryable<BillingDocumentLine>(l => documentIds.Contains(l.DocumentId)).AsNoTracking().OrderBy(l => l.Position)
				.Select(l => new { l.DocumentId, l.Quantity, l.Name }).ToListAsync(cancellationToken))
			.ToLookup(l => l.DocumentId, l => new PurchaseItemDto { Quantity = l.Quantity, Name = l.Name });

		/// <summary>The person of the supplier who sent the quote; of an older quote who wrote it, unless the buyer asked for it (then the writer is the buyer).</summary>
		private static int? SupplierContactId(int? sentByUserId, int createdByUserId, bool isCustomerRequest) => sentByUserId ?? (isCustomerRequest ? null : createdByUserId);

		private async Task<Dictionary<int, string>> NamesAsync(IEnumerable<int?> userIds, CancellationToken cancellationToken)
		{
			var ids = userIds.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
			if (ids.Count == 0) return [];
			return (await (from u in mRepository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking()
						   join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
						   from i in infos.DefaultIfEmpty()
						   select new { u.Id, u.DisplayName, u.FirstName, u.LastName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).ToListAsync(cancellationToken))
				// No sign-in name and no email address: these go to another company, so a person without a name has none here.
				.DistinctBy(u => u.Id).Select(u => new { u.Id, Name = QuoteRules.PersonName(u.InfoFirst, u.InfoLast, u.DisplayName, u.FirstName, u.LastName, null) })
				.Where(u => u.Name.Length > 0 && !u.Name.Contains('@')).ToDictionary(u => u.Id, u => u.Name);
		}

		public async Task<PurchaseQuoteListDto> ListQuotesAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var quotes = Documents().Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.QuoteVisible);
			if (sellerCompanyId != null) quotes = quotes.Where(d => d.SellerCompanyId == sellerCompanyId);
			// Query 1: the rows with the seller's name and the order made from the quote.
			var rows = await (from d in quotes
							  join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
							  join o0 in Documents().Where(PurchaseRules.OrderVisible) on (int?)d.Id equals o0.SourceQuoteId into orders
							  from o in orders.DefaultIfEmpty()
							  join q0 in mRepository.GetQueryable<BillingSalesQuote>().AsNoTracking() on d.Id equals q0.DocumentId into sales
							  from q in sales.DefaultIfEmpty()
							  orderby d.IssueDate descending, d.Id descending
							  select new QuoteRow
							  {
								  IsSales = q != null, IsWithdrawn = q != null && q.IsWithdrawn,
								  SupplierContactUserId = q != null && q.SentByUserId != null ? q.SentByUserId : d.IsCustomerRequest ? null : (int?)d.CreatedByUserId,
								  Id = d.Id, Number = d.Number, StatusId = d.StatusId, SellerCompanyId = d.SellerCompanyId, SellerName = s.Name, IssueDate = d.IssueDate, ExpiryDate = d.ExpiryDate,
								  Total = d.Total, RecurringMonthly = d.RecurringMonthly, OrderId = o == null ? null : o.Id, OrderNumber = o == null ? null : o.Number,
							  }).ToListAsync(cancellationToken);
			var zones = await ZonesAsync(rows.Select(r => r.SellerCompanyId), cancellationToken);
			var lines = await ItemsAsync(rows.Select(r => r.Id).ToList(), cancellationToken);
			var names = await NamesAsync(rows.Select(r => r.SupplierContactUserId), cancellationToken);
			var items = rows.Select(r => ToItem(r, zones[r.SellerCompanyId].Today, lines[r.Id], r.SupplierContactUserId is { } contact ? names.GetValueOrDefault(contact) : null)).ToList();
			return new PurchaseQuoteListDto
			{
				Items = items,
				Summary = new PurchaseQuoteSummaryDto { AwaitingResponse = items.Count(i => i.ShownStatus == PurchaseRules.QuoteSent), Accepted = items.Count(i => i.ShownStatus == PurchaseRules.QuoteAccepted), Total = items.Count },
			};
		}

		private static PurchaseQuoteListItemDto ToItem(QuoteRow r, DateOnly today, IEnumerable<PurchaseItemDto> items, string? supplierContact) => new()
		{
			Items = items.ToList(), SupplierContact = supplierContact,
			Id = r.Id, Number = r.Number, SellerCompanyId = r.SellerCompanyId, SellerName = r.SellerName, ShownStatus = r.IsWithdrawn ? PurchaseRules.QuoteWithdrawn : PurchaseRules.QuoteShown(r.StatusId, r.ExpiryDate, today), IsSalesQuote = r.IsSales,
			IssueDate = r.IssueDate, ExpiryDate = r.ExpiryDate ?? r.IssueDate, Total = r.Total, RecurringMonthly = r.RecurringMonthly, OrderId = r.OrderId, OrderNumber = r.OrderNumber,
		};

		private static PurchaseLineDto ToLine(BillingDocumentLine l) => new()
		{
			Id = l.Id, Sku = l.Sku, Name = l.Name, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, LineAmount = l.LineAmount, IsRecurring = l.IsRecurring,
		};

		public async Task<PurchaseResult<PurchaseQuoteDto>> GetQuoteAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			// Query 1: the header, only when it is the caller's and visible.
			var h = await (from d in Documents().Where(d => d.Id == id && d.BuyerCompanyId == companyId).Where(PurchaseRules.QuoteVisible)
						   join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
						   join c in mRepository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
						   join u0 in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u0.Id into us
						   from u in us.DefaultIfEmpty()
						   join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on d.BuyerContactUserId equals (int?)i0.UserId into uis
						   from ui in uis.DefaultIfEmpty()
						   join o0 in Documents().Where(PurchaseRules.OrderVisible) on (int?)d.Id equals o0.SourceQuoteId into orders
						   from o in orders.DefaultIfEmpty()
						   select new
						   {
							   Doc = d, SellerName = s.Name, BuyerName = c.Name, OrderId = o == null ? (int?)null : o.Id, OrderNumber = o == null ? null : o.Number,
							   HasContact = u != null, Display = u == null ? null : u.DisplayName, First = u == null ? null : u.FirstName, Last = u == null ? null : u.LastName, UserName = u == null ? null : u.UserName, Email = u == null ? null : u.Email,
							   InfoFirst = ui == null ? null : ui.FirstName, InfoLast = ui == null ? null : ui.LastName,
						   }).SingleOrDefaultAsync(cancellationToken);
			if (h == null) return PurchaseResult<PurchaseQuoteDto>.Fail(PurchaseOutcome.QuoteNotFound);
			// Query 2: the lines. Query 3: the seller's zone.
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var today = (await ZonesAsync([h.Doc.SellerCompanyId], cancellationToken))[h.Doc.SellerCompanyId].Today;
			var d0 = h.Doc;
			var salesQuote = await mRepository.GetQueryable<BillingSalesQuote>(q => q.DocumentId == id).AsNoTracking().Select(q => new { q.IsWithdrawn, q.SentByUserId }).FirstOrDefaultAsync(cancellationToken);
			var contactId = SupplierContactId(salesQuote?.SentByUserId, d0.CreatedByUserId, d0.IsCustomerRequest);
			var contactName = contactId is { } c0 ? (await NamesAsync([c0], cancellationToken)).GetValueOrDefault(c0) : null;
			return PurchaseResult<PurchaseQuoteDto>.Ok(new PurchaseQuoteDto
			{
				Id = d0.Id, Number = d0.Number, SellerCompanyId = d0.SellerCompanyId, SellerName = h.SellerName, IsSalesQuote = salesQuote != null,
				Items = lines.Select(l => new PurchaseItemDto { Quantity = l.Quantity, Name = l.Name }).ToList(), SupplierContact = contactName,
				ShownStatus = salesQuote?.IsWithdrawn == true ? PurchaseRules.QuoteWithdrawn : PurchaseRules.QuoteShown(d0.StatusId, d0.ExpiryDate, today),
				IssueDate = d0.IssueDate, ExpiryDate = d0.ExpiryDate ?? d0.IssueDate, Total = d0.Total, RecurringMonthly = d0.RecurringMonthly, OrderId = h.OrderId, OrderNumber = h.OrderNumber,
				BuyerCompanyName = h.BuyerName,
				BuyerContactName = h.HasContact ? QuoteRules.PersonName(h.InfoFirst, h.InfoLast, h.Display, h.First, h.Last, h.UserName) : "", BuyerContactEmail = h.Email,
				TaxRate = d0.TaxRate, Subtotal = d0.Subtotal, TaxAmount = d0.TaxAmount, CustomerNotes = d0.CustomerNote, Lines = lines.Select(ToLine).ToList(),
			});
		}

		private sealed class OrderRow
		{
			public int Id { get; set; }
			public string Number { get; set; } = default!;
			public short StatusId { get; set; }
			public int SellerCompanyId { get; set; }
			public string SellerName { get; set; } = default!;
			public DateOnly IssueDate { get; set; }
			public int SourceQuoteId { get; set; }
			public string SourceQuoteNumber { get; set; } = default!;
			public decimal Total { get; set; }
			public decimal RecurringMonthly { get; set; }
			public DateTime? ClosedAt { get; set; }
			public int? InvoiceId { get; set; }
			public string? InvoiceNumber { get; set; }
			public bool IsSales { get; set; }
		}

		public async Task<PurchaseOrderListDto> ListOrdersAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var orders = Documents().Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.OrderVisible);
			if (sellerCompanyId != null) orders = orders.Where(d => d.SellerCompanyId == sellerCompanyId);
			// Query 1: the orders with the seller's name, the quote number and the invoice, which counts only once it is issued.
			var rows = await (from d in orders
							  join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
							  join q in Documents() on d.SourceQuoteId equals (int?)q.Id
							  join i0 in Documents().Where(PurchaseRules.InvoiceVisible) on (int?)d.Id equals i0.SourceOrderId into invoices
							  from i in invoices.DefaultIfEmpty()
							  orderby d.IssueDate descending, d.Id descending
							  select new OrderRow
							  {
								  Id = d.Id, Number = d.Number, StatusId = d.StatusId, SellerCompanyId = d.SellerCompanyId, SellerName = s.Name, IssueDate = d.IssueDate, SourceQuoteId = q.Id, SourceQuoteNumber = q.Number,
								  IsSales = mRepository.GetQueryable<BillingSalesQuote>().Any(x => x.DocumentId == q.Id),
								  Total = d.Total, RecurringMonthly = d.RecurringMonthly, ClosedAt = d.ClosedAt, InvoiceId = i == null ? null : i.Id, InvoiceNumber = i == null ? null : i.Number,
							  }).ToListAsync(cancellationToken);
			var zones = await ZonesAsync(rows.Select(r => r.SellerCompanyId), cancellationToken);
			var spend = rows.Where(r => r.StatusId == BillingDocumentStatus.Completed && r.ClosedAt != null && CompanyToday.DateOf(zones[r.SellerCompanyId].Zone, r.ClosedAt.Value).Year == zones[r.SellerCompanyId].Today.Year).Sum(r => r.Total);
			// All lines of all orders at once, with what the stage needs.
			var ids = rows.Select(r => r.Id).ToList();
			var lines = (await (from l in mRepository.GetQueryable<BillingDocumentLine>(l => ids.Contains(l.DocumentId)).AsNoTracking()
								join s0 in mRepository.GetQueryable<BillingSalesLine>().AsNoTracking() on l.Id equals s0.LineId into sales
								from s in sales.DefaultIfEmpty()
								join p0 in mRepository.GetQueryable<BillingOrderLineProgress>().AsNoTracking() on l.Id equals p0.LineId into progress
								from p in progress.DefaultIfEmpty()
								orderby l.Position
								select new
								{
									l.DocumentId, l.Quantity, l.Name, Hardware = !l.IsRecurring && s != null && s.CategoryId == ProductCategory.Hardware,
									Shipped = p != null && p.ShippedDate != null, Delivered = p != null && p.DeliveredDate != null,
								}).ToListAsync(cancellationToken)).ToLookup(l => l.DocumentId);
			var partly = (await mRepository.GetQueryable<BillingShipment>(s => ids.Contains(s.OrderId) && s.CancelledAt == null).AsNoTracking().Select(s => s.OrderId).ToListAsync(cancellationToken)).ToHashSet();
			string? Stage(OrderRow r)
			{
				if (!r.IsSales || r.StatusId != BillingDocumentStatus.Open) return null;
				var hardware = lines[r.Id].Where(l => l.Hardware).ToList();
				if (hardware.Count == 0) return null;
				return hardware.All(l => l.Delivered) ? "delivered" : hardware.All(l => l.Shipped) ? "shipped" : partly.Contains(r.Id) || hardware.Any(l => l.Shipped) ? "partlyShipped" : null;
			}
			return new PurchaseOrderListDto
			{
				Items = rows.Select(r => new PurchaseOrderListItemDto
				{
					Id = r.Id, Number = r.Number, SellerCompanyId = r.SellerCompanyId, SellerName = r.SellerName, ShownStatus = PurchaseRules.OrderShown(r.StatusId), IssueDate = r.IssueDate,
					SourceQuoteId = r.SourceQuoteId, SourceQuoteNumber = r.SourceQuoteNumber, Total = r.Total, RecurringMonthly = r.RecurringMonthly, InvoiceId = r.InvoiceId, InvoiceNumber = r.InvoiceNumber,
					IsSalesOrder = r.IsSales, Stage = Stage(r), Items = lines[r.Id].Select(l => new PurchaseItemDto { Quantity = l.Quantity, Name = l.Name }).ToList(),
				}).ToList(),
				Summary = new PurchaseOrderSummaryDto { Open = rows.Count(r => r.StatusId == BillingDocumentStatus.Open), Completed = rows.Count(r => r.StatusId == BillingDocumentStatus.Completed), SpendYtd = spend },
			};
		}

		public async Task<PurchaseResult<PurchaseOrderDto>> GetOrderAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var h = await (from d in Documents().Where(d => d.Id == id && d.BuyerCompanyId == companyId).Where(PurchaseRules.OrderVisible)
						   join s in mRepository.GetQueryable<Company>().AsNoTracking() on d.SellerCompanyId equals s.Id
						   join q in Documents() on d.SourceQuoteId equals (int?)q.Id
						   join t in mRepository.GetQueryable<BillingPaymentTerm>().AsNoTracking() on d.PaymentTermId equals (short?)t.Id
						   join m0 in mRepository.GetQueryable<BillingShippingMethod>().AsNoTracking() on d.ShippingMethodId equals (short?)m0.Id into methods
						   from m in methods.DefaultIfEmpty()
						   join u0 in mRepository.GetQueryable<User>().AsNoTracking() on d.BuyerContactUserId equals (int?)u0.Id into us
						   from u in us.DefaultIfEmpty()
						   join i0 in mRepository.GetQueryable<UserInfo>().AsNoTracking() on d.BuyerContactUserId equals (int?)i0.UserId into uis
						   from ui in uis.DefaultIfEmpty()
						   join v0 in Documents().Where(PurchaseRules.InvoiceVisible) on (int?)d.Id equals v0.SourceOrderId into invoices
						   from v in invoices.DefaultIfEmpty()
						   select new
						   {
							   Doc = d, SellerName = s.Name, QuoteNumber = q.Number, TermName = t.Name, MethodName = m == null ? null : m.Name, InvoiceId = v == null ? (int?)null : v.Id, InvoiceNumber = v == null ? null : v.Number,
							   HasContact = u != null, Display = u == null ? null : u.DisplayName, First = u == null ? null : u.FirstName, Last = u == null ? null : u.LastName, UserName = u == null ? null : u.UserName, Email = u == null ? null : u.Email,
							   InfoFirst = ui == null ? null : ui.FirstName, InfoLast = ui == null ? null : ui.LastName,
						   }).SingleOrDefaultAsync(cancellationToken);
			if (h == null) return PurchaseResult<PurchaseOrderDto>.Fail(PurchaseOutcome.OrderNotFound);
			var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var d0 = h.Doc;
			var today = (await ZonesAsync([d0.SellerCompanyId], cancellationToken))[d0.SellerCompanyId].Today;
			var isSales = await mRepository.GetQueryable<BillingSalesQuote>(q => q.DocumentId == d0.SourceQuoteId).AsNoTracking().AnyAsync(cancellationToken);
			// Only these fields reach the buyer: no cost, list price, manual-price mark, supplier or who updated a line.
			var lineIds = lines.Select(l => l.Id).ToList();
			var kinds = await mRepository.GetQueryable<BillingSalesLine>(s => lineIds.Contains(s.LineId)).AsNoTracking().ToDictionaryAsync(s => s.LineId, s => s.CategoryId, cancellationToken);
			var progress = await mRepository.GetQueryable<BillingOrderLineProgress>(p => lineIds.Contains(p.LineId)).AsNoTracking().ToDictionaryAsync(p => p.LineId, cancellationToken);
			var stopped = await mRepository.GetQueryable<BillingRecurringCharge>(c => c.OrderId == d0.Id && c.BuyerCompanyId == companyId && c.StoppedFrom != null).AsNoTracking()
				.Select(c => new { c.OrderLineId, c.StoppedFrom }).ToListAsync(cancellationToken);
			var orderLines = lines.Select(l =>
			{
				var p = progress.GetValueOrDefault(l.Id);
				var category = kinds.GetValueOrDefault(l.Id);
				var line = ToLine(l);
				return new PurchaseOrderLineDto
				{
					Id = line.Id, Sku = line.Sku, Name = line.Name, Description = line.Description, Unit = line.Unit, Quantity = line.Quantity, UnitPrice = line.UnitPrice, LineAmount = line.LineAmount, IsRecurring = line.IsRecurring,
					Kind = l.IsRecurring ? "plan" : category == ProductCategory.Hardware ? "hardware" : category == ProductCategory.Service ? "service" : "other",
					ShippedDate = p?.ShippedDate, Carrier = p?.Carrier, TrackingNumber = p?.TrackingNumber, DeliveredDate = p?.DeliveredDate, DoneDate = p?.DoneDate, BillingStartDate = p?.BillingStartDate,
					StoppedFrom = stopped.FirstOrDefault(c => c.OrderLineId == l.Id)?.StoppedFrom,
				};
			}).ToList();
			var history = await mInvoices.ForOrderAsync(companyId, d0.Id, cancellationToken);
			var stageOf = orderLines.Where(l => l.Kind == "hardware").ToList();
			var site = isSales ? await OrderSites.ReadAsync(mRepository, d0.Id, cancellationToken) : null;
			string? siteMode = isSales ? (await OrderSites.ModeAsync(mRepository, d0.Id, cancellationToken)).Mode : null;
			return PurchaseResult<PurchaseOrderDto>.Ok(new PurchaseOrderDto
			{
				Site = site, SiteMode = siteMode, Shipments = isSales ? await ShipmentReader.ReadAsync(mRepository, d0.Id, forSeller: false, cancellationToken) : [],
				Id = d0.Id, Number = d0.Number, SellerCompanyId = d0.SellerCompanyId, SellerName = h.SellerName, ShownStatus = PurchaseRules.OrderShown(d0.StatusId), IssueDate = d0.IssueDate,
				SourceQuoteId = d0.SourceQuoteId!.Value, SourceQuoteNumber = h.QuoteNumber, Total = d0.Total, RecurringMonthly = d0.RecurringMonthly, InvoiceId = h.InvoiceId, InvoiceNumber = h.InvoiceNumber,
				BuyerContactName = h.HasContact ? QuoteRules.PersonName(h.InfoFirst, h.InfoLast, h.Display, h.First, h.Last, h.UserName) : null, BuyerContactEmail = h.Email,
				TaxRate = d0.TaxRate, Subtotal = d0.Subtotal, DiscountPercent = d0.DiscountPercent ?? 0m, DiscountAmount = d0.DiscountAmount ?? 0m, ShippingMethodName = h.MethodName, ShippingCost = d0.ShippingCost ?? 0m,
				ShipToAddress = d0.ShipToAddress, TaxAmount = d0.TaxAmount, PaymentTermName = h.TermName, CustomerNotes = d0.CustomerNote, ClosedAt = d0.ClosedAt, Lines = orderLines,
				Today = today, Invoices = history, IsSalesOrder = isSales, Items = lines.Select(l => new PurchaseItemDto { Quantity = l.Quantity, Name = l.Name }).ToList(),
				Stage = !isSales || d0.StatusId != BillingDocumentStatus.Open || stageOf.Count == 0 ? null : stageOf.All(l => l.DeliveredDate != null) ? "delivered" : stageOf.All(l => l.ShippedDate != null) ? "shipped"
					: stageOf.Any(l => l.ShippedDate != null) || await mRepository.GetQueryable<BillingShipment>(s => s.OrderId == d0.Id && s.CancelledAt == null).AnyAsync(cancellationToken) ? "partlyShipped" : null,
			});
		}

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly IPurchaseInvoicesService mInvoices;
	}
}
