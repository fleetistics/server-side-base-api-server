using api_server.CompanySettings;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>A sent or accepted quote that carries a code.</summary>
	public sealed class PromotionUse
	{
		public int PromotionCodeId { get; init; }
		public int BuyerCompanyId { get; init; }
	}

	/// <summary>The code, or why it may not be used.</summary>
	public sealed record PromotionCheck(BillingPromotionCode? Code, string? Reason);

	/// <summary>
	/// Whether a code may be used and what is left of an account's credit. Uses and credit entries are counted here only, so the lists and the checks share one definition.
	/// A caller that writes (a quote taking a code or credit) locks the code row, or the credit rows in Id order, first (<c>FOR UPDATE</c>) and calls the check afterwards,
	/// in the same transaction.
	/// </summary>
	public interface IDiscountRuleService
	{
		Task<DateOnly> TodayAsync(int sellerId, CancellationToken cancellationToken);
		/// <summary><paramref name="exceptDocumentId"/>: the quote being written; its own use does not count.</summary>
		Task<PromotionCheck> CheckCodeAsync(int sellerId, string? code, int buyerCompanyId, int? exceptDocumentId, CancellationToken cancellationToken);
		/// <summary>What is left of all the account's credits that are not voided; the entries of the excepted document do not count.</summary>
		Task<decimal> CreditLeftAsync(int sellerId, int buyerCompanyId, int? exceptDocumentId, CancellationToken cancellationToken);
		/// <summary>One row per sent or accepted quote of the seller that carries a code. A sent quote past its last day (<paramref name="today"/>, the seller's) counts for nothing.</summary>
		IQueryable<PromotionUse> Uses(int sellerId, int? exceptDocumentId, DateOnly today);
		/// <summary>The codes a quote that is not a draft carries: a customer has seen them.</summary>
		IQueryable<int> LockedCodeIds(int sellerId);
		/// <summary>The entries that are not released, without those of a sent quote past its last day.</summary>
		IQueryable<BillingAccountCreditEntry> CountingEntries(int? exceptDocumentId, DateOnly today);
	}

	public sealed class DiscountRuleService : IDiscountRuleService
	{
		public DiscountRuleService(IRepository repository, ICompanySettingsService settings, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mTime = time;
		}

		public async Task<DateOnly> TodayAsync(int sellerId, CancellationToken cancellationToken) =>
			CompanyToday.In(await mSettings.GetTimeZoneIdAsync(sellerId, cancellationToken), mTime.GetUtcNow(), out _);

		public async Task<PromotionCheck> CheckCodeAsync(int sellerId, string? code, int buyerCompanyId, int? exceptDocumentId, CancellationToken cancellationToken)
		{
			var name = PromotionRules.NormalizeCode(code);
			var stored = name.Length == 0 ? null
				: await mRepository.GetQueryable<BillingPromotionCode>(c => c.SellerCompanyId == sellerId && c.Code == name).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			int uses = 0, accountUses = 0;
			var today = await TodayAsync(sellerId, cancellationToken);
			if (stored != null)
			{
				var own = Uses(sellerId, exceptDocumentId, today).Where(u => u.PromotionCodeId == stored.Id);
				uses = await own.CountAsync(cancellationToken);
				accountUses = await own.CountAsync(u => u.BuyerCompanyId == buyerCompanyId, cancellationToken);
			}
			var reason = PromotionRules.Refusal(name, stored, today, uses, accountUses);
			return new PromotionCheck(reason == null ? stored : null, reason);
		}

		public async Task<decimal> CreditLeftAsync(int sellerId, int buyerCompanyId, int? exceptDocumentId, CancellationToken cancellationToken)
		{
			var credits = mRepository.GetQueryable<BillingAccountCredit>(c => c.SellerCompanyId == sellerId && c.BuyerCompanyId == buyerCompanyId && c.VoidedAt == null).AsNoTracking();
			var entries = CountingEntries(exceptDocumentId, await TodayAsync(sellerId, cancellationToken));
			var rows = await credits.Select(c => new { c.Amount, Taken = entries.Where(e => e.CreditId == c.Id).Sum(e => (decimal?)e.Amount) ?? 0 }).ToListAsync(cancellationToken);
			return rows.Sum(r => PromotionRules.CreditLeft(r.Amount, false, r.Taken));
		}

		public IQueryable<PromotionUse> Uses(int sellerId, int? exceptDocumentId, DateOnly today) =>
			from link in mRepository.GetQueryable<BillingDocumentPromotion>().AsNoTracking()
			join d in Quotes(sellerId) on link.DocumentId equals d.Id
			where ((d.StatusId == BillingDocumentStatus.Sent && !(d.ExpiryDate < today)) || d.StatusId == BillingDocumentStatus.Accepted) && d.Id != (exceptDocumentId ?? 0)
			select new PromotionUse { PromotionCodeId = link.PromotionCodeId, BuyerCompanyId = d.BuyerCompanyId };

		public IQueryable<int> LockedCodeIds(int sellerId) =>
			from link in mRepository.GetQueryable<BillingDocumentPromotion>().AsNoTracking()
			join d in Quotes(sellerId) on link.DocumentId equals d.Id
			where d.StatusId != BillingDocumentStatus.Draft
			select link.PromotionCodeId;

		public IQueryable<BillingAccountCreditEntry> CountingEntries(int? exceptDocumentId, DateOnly today)
		{
			var expired = mRepository.GetQueryable<BillingDocument>(d => d.DocumentTypeId == BillingDocumentType.Quote && d.StatusId == BillingDocumentStatus.Sent && d.ExpiryDate < today);
			return mRepository.GetQueryable<BillingAccountCreditEntry>(e => e.ReleasedAt == null && e.DocumentId != (exceptDocumentId ?? 0) && !expired.Any(d => d.Id == e.DocumentId)).AsNoTracking();
		}

		private IQueryable<BillingDocument> Quotes(int sellerId) =>
			mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == sellerId && d.DocumentTypeId == BillingDocumentType.Quote);

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
	}
}
