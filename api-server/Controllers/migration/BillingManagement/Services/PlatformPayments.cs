using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>The operator's own Platform invoices are paid by credit card, ACH or check; every other invoice takes every method.</summary>
	public static class PlatformPayments
	{
		public static readonly short[] Methods = [BillingPaymentMethod.Check, BillingPaymentMethod.Ach, BillingPaymentMethod.Card];

		/// <summary>The methods a payment of this invoice may be recorded with; null = all.</summary>
		public static async Task<List<short>?> LimitAsync(IRepository repository, int sellerId, short contextId, CancellationToken cancellationToken) =>
			contextId == BillingDocumentContext.Platform && await repository.GetQueryable<Company>(c => c.Id == sellerId && c.PermissionLevelId == CompanyPermissionLevel.SiteOwner).AnyAsync(cancellationToken)
				? [.. Methods] : null;
	}
}
