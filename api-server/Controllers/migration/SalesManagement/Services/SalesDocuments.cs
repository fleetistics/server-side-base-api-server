using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	/// <summary>The billing documents of context Sales a user sees in Sales: those of the company as the seller whose customer the user sees in Contacts.</summary>
	public static class SalesDocuments
	{
		public static IQueryable<BillingDocument> Visible(IRepository repository, int companyId, int userId, short documentTypeId)
		{
			var links = SalesVisibility.Links(repository, companyId, userId);
			var closed = SalesAccess.IsClosed(companyId);
			return repository.GetQueryable<BillingDocument>(d => !closed && d.SellerCompanyId == companyId && d.DocumentTypeId == documentTypeId && d.ContextId == BillingDocumentContext.Sales
				&& links.Any(l => l.ContactCompanyId == d.BuyerCompanyId));
		}

		public static IQueryable<BillingDocument> Quotes(IRepository repository, int companyId, int userId) => Visible(repository, companyId, userId, BillingDocumentType.Quote);

		public static IQueryable<BillingDocument> Invoices(IRepository repository, int companyId, int userId) => Visible(repository, companyId, userId, BillingDocumentType.Invoice);

		/// <summary>The pattern of a contains-search for ILike with the escape character <c>\</c>.</summary>
		public static string Like(string text) => "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
	}
}
