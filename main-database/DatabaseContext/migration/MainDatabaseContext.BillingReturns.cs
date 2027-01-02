using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingReturnsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingReturn>(entity =>
			{
				entity.ToTable("bill_return", t => t.HasCheckConstraint("CK_bill_return_quantity", "\"Quantity\" > 0"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Serials).HasMaxLength(ReturnLimits.Serials);
				entity.Property(e => e.Reason).HasMaxLength(ReturnLimits.Reason);
				entity.Property(e => e.ExceptionReason).HasMaxLength(ReturnLimits.Reason);
				entity.Property(e => e.FeeReason).HasMaxLength(ReturnLimits.Reason);
				entity.Property(e => e.SendTo).HasMaxLength(ReturnLimits.Address);
				entity.Property(e => e.Carrier).HasMaxLength(ReturnLimits.Carrier);
				entity.Property(e => e.TrackingNumber).HasMaxLength(ReturnLimits.TrackingNumber);
				entity.Property(e => e.ReceiveNote).HasMaxLength(ReturnLimits.Note);
				entity.Property(e => e.CloseNote).HasMaxLength(ReturnLimits.Note);
				entity.Property(e => e.ReplacementCarrier).HasMaxLength(ReturnLimits.Carrier);
				entity.Property(e => e.ReplacementTracking).HasMaxLength(ReturnLimits.TrackingNumber);
				entity.Property(e => e.ReplacementSerials).HasMaxLength(ReturnLimits.Serials);
				entity.Property(e => e.PlanNote).HasMaxLength(ReturnLimits.EventText);
				entity.Property(e => e.FeePercent).HasPrecision(5, 2);
				entity.Property(e => e.FeeAmount).HasPrecision(12, 2);
				entity.Property(e => e.FinalFeeAmount).HasPrecision(12, 2);
				entity.Property(e => e.ValueAmount).HasPrecision(12, 2);
				entity.Property(e => e.TakenOffAmount).HasPrecision(12, 2);
				entity.Property(e => e.CreditedAmount).HasPrecision(12, 2);
				entity.Property(e => e.RefundAmount).HasPrecision(12, 2);
				entity.HasIndex(e => new { e.SellerCompanyId, e.Number }).IsUnique().HasDatabaseName("UX_bill_return_number");
				entity.HasIndex(e => new { e.SellerCompanyId, e.StatusId }).HasDatabaseName("IX_bill_return_status");
				entity.HasIndex(e => e.BuyerCompanyId).HasDatabaseName("IX_bill_return_BuyerCompanyId");
				entity.HasIndex(e => e.OrderId).HasDatabaseName("IX_bill_return_OrderId");
				entity.HasIndex(e => e.LineId).HasDatabaseName("IX_bill_return_LineId");
				entity.HasIndex(e => e.ShipmentItemId).HasDatabaseName("IX_bill_return_ShipmentItemId");
				entity.HasIndex(e => e.InvoiceId).HasDatabaseName("IX_bill_return_InvoiceId");
				entity.HasIndex(e => e.StockItemId).HasDatabaseName("IX_bill_return_StockItemId");
				entity.HasIndex(e => e.RequestedByUserId).HasDatabaseName("IX_bill_return_RequestedByUserId");
				entity.HasIndex(e => e.FeeChangedByUserId).HasDatabaseName("IX_bill_return_FeeChangedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.BuyerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocumentLine>().WithMany().HasForeignKey(e => e.LineId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingShipmentItem>().WithMany().HasForeignKey(e => e.ShipmentItemId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<db_model.Inventory.StockItem>().WithMany().HasForeignKey(e => e.StockItemId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.FeeChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingReturnEvent>(entity =>
			{
				entity.ToTable("bill_return_event");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Text).HasMaxLength(ReturnLimits.EventText);
				entity.Property(e => e.InternalNote).HasMaxLength(ReturnLimits.EventText);
				entity.HasIndex(e => e.ReturnId).HasDatabaseName("IX_bill_return_event_ReturnId");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_return_event_UserId");
				entity.HasOne<BillingReturn>().WithMany().HasForeignKey(e => e.ReturnId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingQuoteReminder>(entity =>
			{
				entity.ToTable("bill_quote_reminder");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.SentTo).HasMaxLength(ReturnLimits.Email);
				entity.HasIndex(e => new { e.QuoteId, e.SentAt }).HasDatabaseName("IX_bill_quote_reminder_quote");
				entity.HasIndex(e => e.SellerCompanyId).HasDatabaseName("IX_bill_quote_reminder_SellerCompanyId");
				entity.HasIndex(e => e.SentByUserId).HasDatabaseName("IX_bill_quote_reminder_SentByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.QuoteId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SentByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingPaymentIssueMark>(entity =>
			{
				entity.ToTable("bill_payment_issue_mark");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.InvoiceId, e.KindId }).IsUnique().HasFilter("\"ReopenedAt\" IS NULL").HasDatabaseName("UX_bill_payment_issue_mark_open");
				entity.HasIndex(e => e.SellerCompanyId).HasDatabaseName("IX_bill_payment_issue_mark_SellerCompanyId");
				entity.HasIndex(e => e.ResolvedByUserId).HasDatabaseName("IX_bill_payment_issue_mark_ResolvedByUserId");
				entity.HasIndex(e => e.ReopenedByUserId).HasDatabaseName("IX_bill_payment_issue_mark_ReopenedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ResolvedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ReopenedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			// One return gives at most one return payment and one account credit.
			modelBuilder.Entity<BillingPayment>(entity =>
			{
				entity.HasIndex(e => e.ReturnId).IsUnique().HasFilter("\"ReturnId\" IS NOT NULL").HasDatabaseName("UX_bill_payment_ReturnId");
				entity.HasOne<BillingReturn>().WithMany().HasForeignKey(e => e.ReturnId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<BillingAccountCredit>(entity =>
			{
				entity.HasIndex(e => e.ReturnId).IsUnique().HasFilter("\"ReturnId\" IS NOT NULL").HasDatabaseName("UX_bill_account_credit_ReturnId");
				entity.HasOne<BillingReturn>().WithMany().HasForeignKey(e => e.ReturnId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
