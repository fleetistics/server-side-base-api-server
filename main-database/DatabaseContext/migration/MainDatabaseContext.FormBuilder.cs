using db_model.FormBuilder;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createFormBuilderModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<CompanyForm>(entity =>
			{
				entity.ToTable("company_form", t => t.HasCheckConstraint("CK_company_form_status", $"\"StatusId\" BETWEEN 1 AND {FormStatus.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CompanyFormLogo>(entity =>
			{
				entity.ToTable("company_form_logo");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(64);
				entity.Property(e => e.ContentType).HasMaxLength(64);
				entity.HasIndex(e => e.CompanyId);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CompanyFormVersion>(entity =>
			{
				entity.ToTable("company_form_version", t =>
				{
					t.HasCheckConstraint("CK_company_form_version_category", $"\"CategoryId\" BETWEEN 1 AND {FormCategory.Max}");
					t.HasCheckConstraint("CK_company_form_version_logo", $"\"LogoPosition\" BETWEEN 1 AND {FormLogoPosition.Max} AND \"LogoSize\" BETWEEN 1 AND {FormLogoSize.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(FormLimits.Name);
				entity.Property(e => e.Description).HasMaxLength(FormLimits.Description);
				entity.HasIndex(e => new { e.FormId, e.Number }).IsUnique();
				// At most one draft per form.
				entity.HasIndex(e => e.FormId, "UX_company_form_version_draft").IsUnique().HasFilter("\"PublishedDate\" IS NULL");
				entity.HasOne<CompanyForm>().WithMany().HasForeignKey(e => e.FormId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyFormLogo>().WithMany().HasForeignKey(e => e.LogoId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CompanyFormField>(entity =>
			{
				entity.ToTable("company_form_field", t => t.HasCheckConstraint("CK_company_form_field_type", $"\"TypeId\" BETWEEN 1 AND {FormFieldType.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Label).HasMaxLength(FormLimits.Label);
				entity.Property(e => e.Placeholder).HasMaxLength(FormLimits.Placeholder);
				entity.Property(e => e.HelpText).HasMaxLength(FormLimits.HelpText);
				entity.HasIndex(e => new { e.VersionId, e.FieldKey }).IsUnique();
				entity.HasIndex(e => new { e.VersionId, e.Order }).IsUnique();
				entity.HasOne<CompanyFormVersion>().WithMany().HasForeignKey(e => e.VersionId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<CompanyFormFieldOption>(entity =>
			{
				entity.ToTable("company_form_field_option");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Label).HasMaxLength(FormLimits.Label);
				entity.HasIndex(e => new { e.FieldId, e.OptionKey }).IsUnique();
				entity.HasIndex(e => new { e.FieldId, e.Order }).IsUnique();
				entity.HasOne<CompanyFormField>().WithMany().HasForeignKey(e => e.FieldId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
