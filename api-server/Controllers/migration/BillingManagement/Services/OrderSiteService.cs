using api_server.Inventory;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IOrderSiteService
	{
		/// <summary>Staff add or change where an order is delivered. The signed copy does not change.</summary>
		Task<SalesResult<SalesDetailDto>> SaveAsync(int companyId, int userId, int orderId, SalesSitePutDto request, CancellationToken cancellationToken);
	}

	public sealed class OrderSiteService(IRepository repository, ISalesQuotesService quotes, IDiscountRuleService discounts) : IOrderSiteService
	{
		public async Task<SalesResult<SalesDetailDto>> SaveAsync(int companyId, int userId, int orderId, SalesSitePutDto request, CancellationToken cancellationToken)
		{
			SalesResult<int> done;
			try
			{
				done = await StockTransactions.RunAsync<SalesResult<int>>(repository, async () =>
				{
					var result = await SaveLockedAsync(companyId, userId, orderId, request, cancellationToken);
					return (result, result.Outcome == SalesOutcome.Done);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { done = SalesResult<int>.Fail(SalesOutcome.Changed); }
			repository.DbContext.ChangeTracker.Clear();
			return done.Outcome == SalesOutcome.Done ? await quotes.GetAsync(companyId, done.Value, cancellationToken) : SalesResult<SalesDetailDto>.Fail(done.Outcome, errors: done.Errors);
		}

		private async Task<SalesResult<int>> SaveLockedAsync(int companyId, int userId, int orderId, SalesSitePutDto request, CancellationToken cancellationToken)
		{
			var orderType = BillingDocumentType.Order;
			var order = (await repository.DbContext.Set<BillingDocument>()
				.FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {orderId} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {orderType} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
			if (order?.SourceQuoteId is not { } quoteId || !await repository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == quoteId).AnyAsync(cancellationToken))
				return SalesResult<int>.Fail(SalesOutcome.QuoteNotFound);
			if (request.Version != DocumentRules.VersionOf(order.LatestUpdate)) return SalesResult<int>.Fail(SalesOutcome.Changed);
			if (order.StatusId == BillingDocumentStatus.Cancelled) return SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged);

			var (mode, asksInstallDate) = await OrderSites.ModeAsync(repository, orderId, cancellationToken);
			if (mode == OrderSites.None) return SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged);
			var row = await repository.GetQueryable<BillingOrderSite>(s => s.OrderId == orderId).SingleOrDefaultAsync(cancellationToken);
			var errors = new Dictionary<string, string[]>();
			var site = OrderSites.Check(request.Site, mode, asksInstallDate, await discounts.TodayAsync(companyId, cancellationToken), row?.InstallDate, errors);
			if (errors.Count > 0) return SalesResult<int>.Fail(SalesOutcome.Invalid, errors: errors);

			if (row == null)
			{
				row = new BillingOrderSite { OrderId = orderId };
				repository.Create(row);
			}
			OrderSites.Set(row, site, userId);
			// Prints of the order show the address; the order's version moves with every change of its delivery.
			if (OrderSites.Address(site) is { } address) order.ShipToAddress = address;
			repository.DbContext.Entry(order).Property(d => d.Total).IsModified = true;
			await repository.SaveAsync(cancellationToken);
			return SalesResult<int>.Ok(quoteId);
		}
	}
}
