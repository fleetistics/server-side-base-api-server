using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IPurchaseAccountService
	{
		/// <summary>The seller's statement of the caller's account (item 15's statement, unchanged). NoCompany, SellerNotFound or Invalid (Month) on failure. No seller given means the oldest book row.</summary>
		Task<PurchaseResult<StatementDto>> GetStatementAsync(int companyId, int? sellerCompanyId, DateOnly? month, CancellationToken cancellationToken);

		/// <summary>The caller's recurring charges from one seller. NoCompany or SellerNotFound on failure.</summary>
		Task<PurchaseResult<PurchaseSubscriptionDto>> GetSubscriptionAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The buyer's statement and subscription. The statement is <see cref="IStatementsService"/> called with (seller, caller), so the buyer's and the seller's figures come from one code path.
	/// The subscription reads the charges of (seller, caller) with their order line and product category in one query, and the claimed months in a second.
	/// </summary>
	public sealed class PurchaseAccountService : IPurchaseAccountService
	{
		public PurchaseAccountService(IRepository repository, IStatementsService statements)
		{
			mRepository = repository;
			mStatements = statements;
		}

		/// <summary>The seller asked for, when the caller is in its book; else the oldest book row; null when there is none.</summary>
		private async Task<(int Id, string Name)?> SellerAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var books = mRepository.GetQueryable<CompanyAccount>(a => a.CompanyId == companyId).AsNoTracking();
			if (sellerCompanyId != null) books = books.Where(a => a.OwnerCompanyId == sellerCompanyId);
			var row = await (from a in books
							 join s in mRepository.GetQueryable<Company>().AsNoTracking() on a.OwnerCompanyId equals s.Id
							 orderby a.Id
							 select new { s.Id, s.Name }).FirstOrDefaultAsync(cancellationToken);
			return row == null ? null : (row.Id, row.Name);
		}

		public async Task<PurchaseResult<StatementDto>> GetStatementAsync(int companyId, int? sellerCompanyId, DateOnly? month, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return PurchaseResult<StatementDto>.Fail(PurchaseOutcome.NoCompany);
			var seller = await SellerAsync(companyId, sellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<StatementDto>.Fail(PurchaseOutcome.SellerNotFound);
			var r = await mStatements.GetAsync(seller.Value.Id, companyId, month, cancellationToken);
			return r.Outcome switch
			{
				InvoiceOutcome.Done => PurchaseResult<StatementDto>.Ok(r.Value!),
				InvoiceOutcome.Invalid => PurchaseResult<StatementDto>.Fail(PurchaseOutcome.Invalid, r.Errors),
				InvoiceOutcome.NoCompany => PurchaseResult<StatementDto>.Fail(PurchaseOutcome.NoCompany),
				_ => PurchaseResult<StatementDto>.Fail(PurchaseOutcome.SellerNotFound),
			};
		}

		public async Task<PurchaseResult<PurchaseSubscriptionDto>> GetSubscriptionAsync(int companyId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return PurchaseResult<PurchaseSubscriptionDto>.Fail(PurchaseOutcome.NoCompany);
			var seller = await SellerAsync(companyId, sellerCompanyId, cancellationToken);
			if (seller == null) return PurchaseResult<PurchaseSubscriptionDto>.Fail(PurchaseOutcome.SellerNotFound);
			var sellerId = seller.Value.Id;
			// Query 2: the charges with the order line (price, yearly amount) and the product's category.
			var charges = await (from c in mRepository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == sellerId && c.BuyerCompanyId == companyId).AsNoTracking()
								 join l in mRepository.GetQueryable<BillingDocumentLine>().AsNoTracking() on c.OrderLineId equals l.Id
								 join p0 in mRepository.GetQueryable<Product>().AsNoTracking() on c.ProductId equals (int?)p0.Id into ps
								 from p in ps.DefaultIfEmpty()
								 select new { c.Id, c.Sku, c.Name, c.Quantity, c.Unit, c.MonthlyAmount, c.StartMonth, c.StoppedFrom, l.UnitPrice, l.LineAmount, CategoryId = p == null ? (short?)null : p.CategoryId }).ToListAsync(cancellationToken);
			// Query 3: the claimed months of those charges.
			var ids = charges.Select(c => c.Id).ToList();
			var claims = ids.Count == 0 ? [] : (await mRepository.GetQueryable<BillingRecurringChargeMonth>(m => ids.Contains(m.ChargeId)).AsNoTracking().Select(m => new { m.ChargeId, m.Month }).ToListAsync(cancellationToken))
				.GroupBy(m => m.ChargeId).ToDictionary(g => g.Key, g => g.Select(m => m.Month).ToHashSet());
			var pauses = ids.Count == 0 ? [] : (await mRepository.GetQueryable<BillingRecurringPause>(p => ids.Contains(p.ChargeId)).AsNoTracking().ToListAsync(cancellationToken))
				.GroupBy(p => p.ChargeId).ToDictionary(g => g.Key, g => g.ToList());
			var rows = charges.Select(c =>
			{
				var period = PurchaseRules.PeriodOf(c.Unit);
				return new PurchaseChargeDto
				{
					Id = c.Id, Sku = c.Sku, Name = c.Name, Quantity = c.Quantity, Unit = c.Unit, UnitPrice = c.UnitPrice, Period = period, Amount = period == PurchaseRules.PeriodYear ? c.LineAmount : c.MonthlyAmount,
					MonthlyAmount = c.MonthlyAmount, StartMonth = c.StartMonth, NextBill = PurchaseRules.NextBill(c.StartMonth, c.StoppedFrom, claims.GetValueOrDefault(c.Id) ?? [], pauses.GetValueOrDefault(c.Id)), IsActive = c.StoppedFrom == null, StoppedFrom = c.StoppedFrom,
				};
			}).OrderByDescending(c => c.IsActive).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id).ToList();
			var active = charges.Where(c => c.StoppedFrom == null).ToList();
			return PurchaseResult<PurchaseSubscriptionDto>.Ok(new PurchaseSubscriptionDto
			{
				SellerCompanyId = sellerId, SellerName = seller.Value.Name, MonthlyTotal = active.Sum(c => c.MonthlyAmount),
				Licenses = active.Where(c => c.CategoryId == ProductCategory.Subscription).Sum(c => c.Quantity), ActiveCount = active.Count, Charges = rows,
			});
		}

		private readonly IRepository mRepository;
		private readonly IStatementsService mStatements;
	}
}
