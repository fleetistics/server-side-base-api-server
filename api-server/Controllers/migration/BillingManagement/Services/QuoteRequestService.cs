using api_server.Notifications;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using api_server.CompanySettings;
using api_server.Inventory;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IQuoteRequestService
	{
		/// <summary>The customer's requests and the seller a new one goes to. NotAnAccount on failure.</summary>
		Task<OrderResult<QuoteRequestPageDto>> MineAsync(int buyerCompanyId, int? sellerCompanyId, CancellationToken cancellationToken);
		Task<OrderResult<QuoteRequestDto>> CreateAsync(int buyerCompanyId, int userId, QuoteRequestWriteDto request, CancellationToken cancellationToken);
		/// <summary>A request with the products and quantities of an own order, to the seller of that order.</summary>
		Task<OrderResult<QuoteRequestDto>> ReorderAsync(int buyerCompanyId, int userId, int orderId, CancellationToken cancellationToken);
		/// <summary>The seller's requests that have no quote sent and are not closed, oldest first.</summary>
		Task<List<QuoteRequestDto>> OpenAsync(int sellerCompanyId, CancellationToken cancellationToken);
		Task<OrderResult<QuoteRequestStartDto>> StartAsync(int sellerCompanyId, int id, CancellationToken cancellationToken);
		Task<OrderResult<List<QuoteRequestDto>>> CloseAsync(int sellerCompanyId, int userId, int id, QuoteRequestCloseDto request, CancellationToken cancellationToken);
	}

	/// <summary>Requests of customers for a quote. The state is not stored: closed, else the state of the linked quote, else sent.</summary>
	public static class QuoteRequests
	{
		public const string Sent = "sent";
		public const string Preparing = "preparing";
		public const string Quoted = "quoted";
		public const string Closed = "closed";

		/// <summary>A quote that was withdrawn before it was ever sent leaves the request open, and so does one that was moved to another customer.</summary>
		public static string StateOf(bool closed, short? quoteStatus, bool quoteSent) =>
			closed ? Closed : quoteStatus switch
			{
				null => Sent,
				BillingDocumentStatus.Draft => Preparing,
				BillingDocumentStatus.Declined when !quoteSent => Sent,
				_ => Quoted,
			};

		/// <summary>Sets the quote of a request inside the caller's transaction. False when the request can't take it.</summary>
		public static async Task<bool> LinkAsync(IRepository repository, int sellerCompanyId, int requestId, int buyerCompanyId, int quoteId, CancellationToken cancellationToken)
		{
			var request = await LockAsync(repository, sellerCompanyId, requestId, cancellationToken);
			if (request == null || request.BuyerCompanyId != buyerCompanyId || request.ClosedAt != null) return false;
			if (request.QuoteId is { } other)
			{
				var quote = await repository.GetQueryable<BillingDocument>(d => d.Id == other && d.BuyerCompanyId == buyerCompanyId).AsNoTracking().Select(d => new { d.StatusId }).FirstOrDefaultAsync(cancellationToken);
				var sent = await repository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == other && s.SentAt != null).AnyAsync(cancellationToken);
				if (StateOf(false, quote?.StatusId, sent) != Sent) return false;
			}
			request.QuoteId = quoteId;
			return true;
		}

		public static async Task<BillingQuoteRequest?> LockAsync(IRepository repository, int sellerCompanyId, int id, CancellationToken cancellationToken) =>
			(await repository.DbContext.Set<BillingQuoteRequest>()
				.FromSql($"SELECT * FROM bill_quote_request WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {sellerCompanyId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
	}

	public sealed class QuoteRequestService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IQuoteRequestService
	{
		private const int ShownMost = 200;

		public async Task<OrderResult<QuoteRequestPageDto>> MineAsync(int buyerCompanyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var books = await CustomerBooks.ReadAsync(repository, buyerCompanyId, cancellationToken);
			var book = sellerCompanyId == null ? books.FirstOrDefault() : books.FirstOrDefault(b => b.SellerCompanyId == sellerCompanyId);
			if (book == null) return OrderResult<QuoteRequestPageDto>.Fail(OrderOutcome.NotAnAccount);
			var zone = await settings.GetTimeZoneIdAsync(book.SellerCompanyId, cancellationToken);
			var items = await ReadAsync(repository.GetQueryable<BillingQuoteRequest>(r => r.BuyerCompanyId == buyerCompanyId).OrderByDescending(r => r.Id).Take(ShownMost), forSeller: false, cancellationToken);
			return OrderResult<QuoteRequestPageDto>.Ok(new QuoteRequestPageDto
			{
				SellerCompanyId = book.SellerCompanyId, SellerName = book.SellerName, Today = CompanyToday.In(zone, time.GetUtcNow(), out _), Items = items,
				Sellers = books.Select(b => new QuickOrderSellerDto { CompanyId = b.SellerCompanyId, Name = b.SellerName }).ToList(),
			});
		}

		public async Task<OrderResult<QuoteRequestDto>> CreateAsync(int buyerCompanyId, int userId, QuoteRequestWriteDto request, CancellationToken cancellationToken)
		{
			var books = await CustomerBooks.ReadAsync(repository, buyerCompanyId, cancellationToken);
			var book = request.SellerCompanyId == null ? books.FirstOrDefault() : books.FirstOrDefault(b => b.SellerCompanyId == request.SellerCompanyId);
			if (book == null) return OrderResult<QuoteRequestDto>.Fail(OrderOutcome.NotAnAccount);
			var zone = await settings.GetTimeZoneIdAsync(book.SellerCompanyId, cancellationToken);
			var today = CompanyToday.In(zone, time.GetUtcNow(), out _);

			var errors = new Dictionary<string, string[]>();
			var need = QuoteRules.Normalize(request.Need);
			if (need == null) errors["Need"] = ["Say what you need."];
			else if (need.Length > OrderCareLimits.Need) errors["Need"] = [$"At most {OrderCareLimits.Need} characters."];
			else if (CardNumberRule.Holds(need)) errors["Need"] = [CardNumberRule.Message];
			if (request.Vehicles is < 1 or > OrderCareLimits.Vehicles) errors["Vehicles"] = [$"Enter a whole number from 1 to {OrderCareLimits.Vehicles}."];
			if (request.NeededBy < today) errors["NeededBy"] = ["Pick today or a later day."];
			if (errors.Count > 0) return OrderResult<QuoteRequestDto>.Fail(OrderOutcome.Invalid, errors);

			return await AddAsync(buyerCompanyId, userId, book.SellerCompanyId, need!, request.Vehicles, request.NeededBy, null, [], cancellationToken);
		}

		public async Task<OrderResult<QuoteRequestDto>> ReorderAsync(int buyerCompanyId, int userId, int orderId, CancellationToken cancellationToken)
		{
			var order = await repository.GetQueryable<BillingDocument>(d => d.Id == orderId && d.BuyerCompanyId == buyerCompanyId).Where(PurchaseRules.OrderVisible).AsNoTracking()
				.Select(d => new { d.Id, d.Number, d.SellerCompanyId }).FirstOrDefaultAsync(cancellationToken);
			if (order == null) return OrderResult<QuoteRequestDto>.Fail(OrderOutcome.OrderNotFound);
			var books = await CustomerBooks.ReadAsync(repository, buyerCompanyId, cancellationToken);
			if (books.All(b => b.SellerCompanyId != order.SellerCompanyId)) return OrderResult<QuoteRequestDto>.Fail(OrderOutcome.NotAnAccount);
			var lines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId).AsNoTracking().OrderBy(l => l.Position).Select(l => new { l.ProductId, l.Sku, l.Name, l.Quantity }).ToListAsync(cancellationToken);
			var items = lines.Select(l => new BillingQuoteRequestItem
			{
				ProductId = ((int?)l.ProductId) ?? 0, Sku = Cut(l.Sku, OrderCareLimits.ProductSku), Name = Cut(l.Name, OrderCareLimits.ProductName), Quantity = l.Quantity,
			}).ToList();
			return await AddAsync(buyerCompanyId, userId, order.SellerCompanyId, $"Reorder of order {order.Number}", null, null, order.Id, items, cancellationToken);
		}

		private static string Cut(string? value, int max) => value == null ? "" : value.Length > max ? value[..max] : value;

		private async Task<OrderResult<QuoteRequestDto>> AddAsync(int buyerCompanyId, int userId, int sellerId, string need, int? vehicles, DateOnly? neededBy, int? sourceOrderId,
			List<BillingQuoteRequestItem> items, CancellationToken cancellationToken)
		{
			var id = await StockTransactions.RunAsync<int>(repository, async () =>
			{
				// The requests of one customer with one seller queue on the book row, so the limit is exact.
				await repository.DbContext.Database.ExecuteSqlAsync($"SELECT 1 FROM account_company_account WHERE \"OwnerCompanyId\" = {sellerId} AND \"CompanyId\" = {buyerCompanyId} FOR UPDATE", cancellationToken);
				var open = await ReadAsync(repository.GetQueryable<BillingQuoteRequest>(r => r.SellerCompanyId == sellerId && r.BuyerCompanyId == buyerCompanyId && r.ClosedAt == null), forSeller: true, cancellationToken);
				if (open.Count(r => r.State != QuoteRequests.Quoted) >= OrderLimits.QuickOpenRequests) return (0, false);
				var now = time.GetUtcNow().UtcDateTime;
				var row = new BillingQuoteRequest
				{
					SellerCompanyId = sellerId, BuyerCompanyId = buyerCompanyId, RequestedByUserId = userId, Need = need, Vehicles = vehicles, NeededBy = neededBy, SourceOrderId = sourceOrderId, CreationDate = now,
				};
				repository.Create(row);
				await repository.SaveAsync(cancellationToken);
				foreach (var item in items)
				{
					// A fresh copy: a retry of the transaction inserts new rows.
					repository.Create(new BillingQuoteRequestItem { RequestId = row.Id, ProductId = item.ProductId, Sku = item.Sku, Name = item.Name, Quantity = item.Quantity });
				}
				await repository.SaveAsync(cancellationToken);
				await PageNotices.TellAsync(repository, NoticePage.SellerQuotes, sellerId, userId, "Quote request received",
					[$"Customer {await PageNotices.CompanyAsync(repository, buyerCompanyId, cancellationToken)}"], NoticePage.SellerQuotes.Record("request", row.Id), now, cancellationToken);
				return (row.Id, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			if (id == 0) return OrderResult<QuoteRequestDto>.Fail(OrderOutcome.QuickOrderLimit);
			return OrderResult<QuoteRequestDto>.Ok((await ReadAsync(repository.GetQueryable<BillingQuoteRequest>(r => r.Id == id && r.BuyerCompanyId == buyerCompanyId), forSeller: false, cancellationToken)).Single());
		}

		public async Task<List<QuoteRequestDto>> OpenAsync(int sellerCompanyId, CancellationToken cancellationToken)
		{
			var rows = await ReadAsync(repository.GetQueryable<BillingQuoteRequest>(r => r.SellerCompanyId == sellerCompanyId && r.ClosedAt == null).OrderBy(r => r.Id), forSeller: true, cancellationToken);
			return rows.Where(r => r.State != QuoteRequests.Quoted).Take(ShownMost).ToList();
		}

		public async Task<OrderResult<QuoteRequestStartDto>> StartAsync(int sellerCompanyId, int id, CancellationToken cancellationToken)
		{
			var request = (await ReadAsync(repository.GetQueryable<BillingQuoteRequest>(r => r.Id == id && r.SellerCompanyId == sellerCompanyId), forSeller: true, cancellationToken)).SingleOrDefault();
			if (request == null) return OrderResult<QuoteRequestStartDto>.Fail(OrderOutcome.OrderNotFound);
			if (request.State != QuoteRequests.Sent) return OrderResult<QuoteRequestStartDto>.Fail(OrderOutcome.OrderStatusChanged);
			var ids = request.Items.Select(i => i.ProductId).ToList();
			var unpriced = repository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet);
			var sellable = (await repository.GetQueryable<Product>(p => p.SellerCompanyId == sellerCompanyId && ids.Contains(p.Id) && p.IsActive && !unpriced.Any(d => d.ProductId == p.Id)).AsNoTracking()
				.Select(p => p.Id).ToListAsync(cancellationToken)).ToHashSet();
			// A quote line takes a whole quantity from 1, and one line per product.
			bool Fits(QuoteRequestItemDto i) => sellable.Contains(i.ProductId) && i.Quantity >= 1 && i.Quantity == Math.Floor(i.Quantity);
			var userId = await repository.GetQueryable<BillingQuoteRequest>(r => r.Id == id && r.SellerCompanyId == sellerCompanyId).Select(r => r.RequestedByUserId).SingleAsync(cancellationToken);
			return OrderResult<QuoteRequestStartDto>.Ok(new QuoteRequestStartDto
			{
				Request = request, ContactUserId = userId,
				Lines = request.Items.Where(Fits).GroupBy(i => i.ProductId).Select(g => new SalesLineInDto { ProductId = g.Key, Quantity = g.Sum(i => i.Quantity) }).ToList(),
				LeftOut = request.Items.Where(i => !Fits(i)).Select(i => i.Name).ToList(),
			});
		}

		public async Task<OrderResult<List<QuoteRequestDto>>> CloseAsync(int sellerCompanyId, int userId, int id, QuoteRequestCloseDto request, CancellationToken cancellationToken)
		{
			var note = QuoteRules.Normalize(request.Note);
			var problem = note == null ? "Write a note. The customer reads it." : note.Length > OrderCareLimits.CloseNote ? $"At most {OrderCareLimits.CloseNote} characters." : CardNumberRule.Holds(note) ? CardNumberRule.Message : null;
			if (problem != null) return OrderResult<List<QuoteRequestDto>>.Fail(OrderOutcome.Invalid, new Dictionary<string, string[]> { ["Note"] = [problem] });
			var outcome = await StockTransactions.RunAsync<OrderOutcome>(repository, async () =>
			{
				var row = await QuoteRequests.LockAsync(repository, sellerCompanyId, id, cancellationToken);
				if (row == null) return (OrderOutcome.OrderNotFound, false);
				var state = (await ReadAsync(repository.GetQueryable<BillingQuoteRequest>(r => r.Id == id && r.SellerCompanyId == sellerCompanyId), forSeller: true, cancellationToken)).Single().State;
				if (row.ClosedAt != null || state == QuoteRequests.Quoted || request.Version != DocumentRules.VersionOf(row.LatestUpdate)) return (OrderOutcome.OrderStatusChanged, false);
				row.ClosedAt = time.GetUtcNow().UtcDateTime;
				row.ClosedByUserId = userId;
				row.CloseNote = note;
				await repository.SaveAsync(cancellationToken);
				await PageNotices.TellAsync(repository, NoticePage.BuyerQuotes, row.BuyerCompanyId, userId, "Your quote request was closed",
					[$"From {await PageNotices.CompanyAsync(repository, sellerCompanyId, cancellationToken)}"], NoticePage.BuyerQuotes.Record("request", row.Id), row.ClosedAt.Value, cancellationToken);
				return (OrderOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return outcome == OrderOutcome.Done ? OrderResult<List<QuoteRequestDto>>.Ok(await OpenAsync(sellerCompanyId, cancellationToken)) : OrderResult<List<QuoteRequestDto>>.Fail(outcome);
		}

		private async Task<List<QuoteRequestDto>> ReadAsync(IQueryable<BillingQuoteRequest> query, bool forSeller, CancellationToken cancellationToken)
		{
			var rows = await query.AsNoTracking().ToListAsync(cancellationToken);
			var ids = rows.Select(r => r.Id).ToList();
			var items = (await repository.GetQueryable<BillingQuoteRequestItem>(i => ids.Contains(i.RequestId)).AsNoTracking().OrderBy(i => i.Id).ToListAsync(cancellationToken)).ToLookup(i => i.RequestId);
			var quoteIds = rows.Where(r => r.QuoteId != null).Select(r => r.QuoteId!.Value).ToList();
			var quotes = await repository.GetQueryable<BillingDocument>(d => quoteIds.Contains(d.Id)).AsNoTracking().Select(d => new { d.Id, d.Number, d.StatusId, d.BuyerCompanyId }).ToDictionaryAsync(d => d.Id, cancellationToken);
			var sent = (await repository.GetQueryable<BillingSalesQuote>(s => quoteIds.Contains(s.DocumentId) && s.SentAt != null).AsNoTracking().Select(s => s.DocumentId).ToListAsync(cancellationToken)).ToHashSet();
			var orderIds = rows.Where(r => r.SourceOrderId != null).Select(r => r.SourceOrderId!.Value).ToList();
			var orders = await repository.GetQueryable<BillingDocument>(d => orderIds.Contains(d.Id)).AsNoTracking().Select(d => new { d.Id, d.Number }).ToDictionaryAsync(d => d.Id, d => d.Number, cancellationToken);
			var companyIds = rows.SelectMany(r => new[] { r.SellerCompanyId, r.BuyerCompanyId }).Distinct().ToList();
			var companies = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			var userIds = rows.Select(r => r.RequestedByUserId).Distinct().ToList();
			var people = await PersonNames.ReadAsync(repository, userIds, cancellationToken);
			return rows.Select(r =>
			{
				var quote = r.QuoteId is { } q && quotes.TryGetValue(q, out var found) && found.BuyerCompanyId == r.BuyerCompanyId ? found : null;
				var state = QuoteRequests.StateOf(r.ClosedAt != null, quote?.StatusId, quote != null && sent.Contains(quote.Id));
				// A draft stays the seller's own until it is sent.
				var shown = quote != null && (state == QuoteRequests.Quoted || (forSeller && state == QuoteRequests.Preparing));
				return new QuoteRequestDto
				{
					Id = r.Id, Version = DocumentRules.VersionOf(r.LatestUpdate), State = state, SellerCompanyId = r.SellerCompanyId, SellerName = companies.GetValueOrDefault(r.SellerCompanyId) ?? "",
					BuyerCompanyId = r.BuyerCompanyId, AccountName = companies.GetValueOrDefault(r.BuyerCompanyId) ?? "", RequestedByName = people.GetValueOrDefault(r.RequestedByUserId) ?? "",
					Need = r.Need, Vehicles = r.Vehicles, NeededBy = r.NeededBy, SourceOrderNumber = r.SourceOrderId is { } o ? orders.GetValueOrDefault(o) : null,
					Items = items[r.Id].Select(i => new QuoteRequestItemDto { ProductId = i.ProductId, Name = i.Name, Quantity = i.Quantity }).ToList(),
					QuoteId = shown ? quote!.Id : null, QuoteNumber = shown ? quote!.Number : null, CloseNote = r.CloseNote,
					ClosedAt = r.ClosedAt is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null, CreationDate = DateTime.SpecifyKind(r.CreationDate, DateTimeKind.Utc),
				};
			}).ToList();
		}
	}
}
