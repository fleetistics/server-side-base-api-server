using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createBillingTermsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<BillingTermsVersion>(entity =>
			{
				entity.ToTable("bill_terms_version", t => t.HasCheckConstraint("CK_bill_terms_version_content",
					$"(\"SourceId\" = {TermsSource.Text} AND \"Text\" IS NOT NULL AND \"FileName\" IS NULL) OR (\"SourceId\" = {TermsSource.Pdf} AND \"FileName\" IS NOT NULL AND \"Text\" IS NULL)"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Title).HasMaxLength(TermsLimits.Title);
				entity.Property(e => e.Version).HasMaxLength(TermsLimits.Version);
				entity.Property(e => e.Note).HasMaxLength(TermsLimits.Note);
				entity.Property(e => e.FileName).HasMaxLength(TermsLimits.FileName);
				entity.Property(e => e.Sha256).HasMaxLength(TermsLimits.Sha256);
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Version).UseCollation(CaseInsensitiveCollation);
				}
				entity.HasIndex(e => new { e.SellerCompanyId, e.Version }).IsUnique().HasDatabaseName("UX_bill_terms_version_version");
				entity.HasIndex(e => e.CreatedByUserId).HasDatabaseName("IX_bill_terms_version_CreatedByUserId");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.SellerCompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<BillingDocumentTerms>(entity =>
			{
				entity.ToTable("bill_document_terms");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.DocumentId).IsUnique().HasDatabaseName("UX_bill_document_terms_DocumentId");
				entity.HasIndex(e => e.TermsVersionId).HasDatabaseName("IX_bill_document_terms_TermsVersionId");
				entity.HasOne<BillingDocument>().WithMany().HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<BillingTermsVersion>().WithMany().HasForeignKey(e => e.TermsVersionId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
