using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingSignatureModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingSignatureDocument>(entity =>
			{
				entity.ToTable("bill_signature_document", t => t.HasCheckConstraint("CK_bill_signature_document_status", "\"StatusId\" BETWEEN 1 AND 5"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(SignatureLimits.Name);
				entity.Property(e => e.Note).HasMaxLength(SignatureLimits.Note);
				entity.Property(e => e.SignerName).HasMaxLength(SignatureLimits.SignerName);
				entity.Property(e => e.SignerRole).HasMaxLength(SignatureLimits.SignerRole);
				entity.Property(e => e.FileName).HasMaxLength(SignatureLimits.FileName);
				entity.Property(e => e.Sha256).HasMaxLength(SalesQuoteLimits.Sha256);
				entity.Property(e => e.CloseReason).HasMaxLength(SignatureLimits.Reason);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique().HasDatabaseName("UX_bill_signature_document_number");
				entity.HasIndex(e => new { e.CompanyId, e.SentAt }).HasDatabaseName("IX_bill_signature_document_company_sent");
				entity.HasIndex(e => new { e.SignerUserId, e.SignerCompanyId }).HasDatabaseName("IX_bill_signature_document_signer");
				entity.HasIndex(e => e.SignerCompanyId).HasDatabaseName("IX_bill_signature_document_SignerCompanyId");
				entity.HasIndex(e => e.SentByUserId).HasDatabaseName("IX_bill_signature_document_SentByUserId");
				entity.HasIndex(e => e.ClosedByUserId).HasDatabaseName("IX_bill_signature_document_ClosedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SignerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SignerUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SentByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDocumentSignature>(entity =>
			{
				entity.ToTable("bill_document_signature");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.SignerName).HasMaxLength(SalesQuoteLimits.SignerName);
				entity.Property(e => e.IpAddress).HasMaxLength(SalesQuoteLimits.IpAddress);
				entity.Property(e => e.Sha256).HasMaxLength(SalesQuoteLimits.Sha256);
				entity.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("UX_bill_document_signature_DocumentId");
				entity.HasIndex(e => e.UserId).HasDatabaseName("IX_bill_document_signature_UserId");
				entity.HasOne<BillingSignatureDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
