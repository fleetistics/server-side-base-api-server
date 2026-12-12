using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The one place that says what an open invoice is, shared by the Invoices KPIs, the Accounts list and the statement. The filter repeats the predicate of the partial index
	/// IX_bill_document_open_invoice verbatim (the index serves a query only then), so every balance, past-due and at-risk read touches the open invoices only, whatever the history. Static: no state.
	/// </summary>
	public static class BillingBalanceReader
	{
		/// <summary>The seller's issued invoices with a balance above 0.</summary>
		public static IQueryable<BillingDocument> Open(IQueryable<BillingDocument> documents, int sellerCompanyId) =>
			documents.Where(d => d.SellerCompanyId == sellerCompanyId && d.DocumentTypeId == BillingDocumentType.Invoice && d.StatusId == BillingDocumentStatus.Issued && d.PaidAmount + d.WrittenOffAmount < d.Total);

		/// <summary>The open invoices that are past due on <paramref name="today"/>.</summary>
		public static IQueryable<BillingDocument> PastDue(IQueryable<BillingDocument> documents, int sellerCompanyId, DateOnly today) =>
			Open(documents, sellerCompanyId).Where(d => d.DueDate < today);
	}
}
