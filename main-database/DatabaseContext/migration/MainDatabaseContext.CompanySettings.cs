using db_model.Companies;
using db_model.CompanySettings;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createCompanySettingsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<CompanyDocumentLogo>(entity =>
			{
				entity.ToTable("company_document_logo");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.Property(e => e.FileName).HasMaxLength(64);
				entity.Property(e => e.ContentType).HasMaxLength(64);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<CompanyEmailTemplate>(entity =>
			{
				entity.ToTable("company_email_template", t => t.HasCheckConstraint("CK_company_email_template_kind", $"\"KindId\" BETWEEN 1 AND {EmailTemplateKind.Max}"));
				entity.HasKey(e => new { e.CompanyId, e.KindId });
				entity.Property(e => e.Subject).HasMaxLength(EmailTemplateLimits.Subject);
				entity.Property(e => e.Text).HasMaxLength(EmailTemplateLimits.Text);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
