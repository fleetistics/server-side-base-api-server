using api_server.AuditLogs;
using db_model.AccountManagement;
using db_model.AuditLogs;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;

namespace api_server.AccountManagement
{
	/// <summary>The rules shared by every writer of an account's payment settings: each change is logged, with who and why. All calls are made inside the caller's transaction.</summary>
	public static class PaymentSettings
	{
		public static string OnOff(bool value) => value ? "On" : "Off";
		public static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
		public static string? MonthText(DateOnly? value) => value?.ToString("yyyy-MM", CultureInfo.InvariantCulture);

		public static void Log(IRepository repository, int ownerCompanyId, int companyId, short kindId, string? oldValue, string? newValue, int userId, DateTime now, string? reason = null) =>
			repository.Create(new CompanyAccountPaymentLog
			{
				OwnerCompanyId = ownerCompanyId, CompanyId = companyId, KindId = kindId, OldValue = oldValue, NewValue = newValue, UserId = userId, CreationDate = now, Reason = reason,
			});

		public static void Audit(IRepository repository, int userId, int companyId, int sessionId, DateTime now, short actionType, string summary, object details) => repository.Create(new AuditLog
		{
			Date = now, UserId = userId, CompanyId = companyId, UserSessionId = sessionId, AuditActionTypeId = actionType,
			Summary = summary.Length > AuditLogsConstants.SummaryMax ? summary[..AuditLogsConstants.SummaryMax] : summary, Details = JsonSerializer.Serialize(details),
		});

		/// <summary>Turns purchase orders on or off on a tracked account row; true when it changed. Off also takes the choice from the quotes not yet signed.</summary>
		public static async Task<bool> SetPurchaseOrdersAsync(IRepository repository, CompanyAccount row, bool allowed, int userId, DateTime now, CancellationToken cancellationToken)
		{
			if (row.PurchaseOrdersAllowed == allowed) return false;
			Log(repository, row.OwnerCompanyId, row.CompanyId, AccountPaymentLogKind.PurchaseOrders, OnOff(row.PurchaseOrdersAllowed), OnOff(allowed), userId, now);
			row.PurchaseOrdersAllowed = allowed;
			if (allowed) return true;
			var seller = row.OwnerCompanyId;
			var buyer = row.CompanyId;
			var order = QuotePayMethod.PurchaseOrder;
			var draft = BillingDocumentStatus.Draft;
			var sent = BillingDocumentStatus.Sent;
			// A quote that offered only a purchase order offers the other three afterwards.
			await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"""
				UPDATE bill_sales_quote s SET "PaymentMethods" = CASE WHEN cardinality(array_remove(s."PaymentMethods", {order})) = 0
					THEN ARRAY[1, 2, 3]::smallint[] ELSE array_remove(s."PaymentMethods", {order}) END, "LatestUpdate" = now()
				FROM bill_document d
				WHERE d."Id" = s."DocumentId" AND d."SellerCompanyId" = {seller} AND d."BuyerCompanyId" = {buyer} AND d."StatusId" IN ({draft}, {sent}) AND {order} = ANY(s."PaymentMethods")
				""", cancellationToken);
			return true;
		}
	}
}
