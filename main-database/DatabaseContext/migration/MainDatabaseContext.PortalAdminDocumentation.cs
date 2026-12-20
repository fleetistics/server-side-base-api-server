using db_model.AppStructure;
using db_model.CustomerDocumentation;
using db_model.PortalAdminDocumentation;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createPortalAdminDocumentationModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<ApplicationPageDoc>(entity =>
			{
				entity.ToTable("application_page_doc");
				// 1:1 detail of the page: the page id is the key (shared-key pattern, as UserLocationPrivacy).
				entity.HasKey(e => e.ApplicationPageId);
				entity.Property(e => e.ApplicationPageId).ValueGeneratedNever();
				entity.Property(e => e.Overview).HasMaxLength(PortalAdminDocumentationLimits.OverviewMax);
				// Ordered display lists, never filtered on: jsonb strings.
				entity.Property(e => e.CapabilitiesJson).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
				entity.Property(e => e.StepsJson).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
				entity.Property(e => e.Tips).HasMaxLength(CustomerDocumentationLimits.TipsMax);
				entity.Property(e => e.ReviewedAt).HasColumnType("date");
				entity.HasIndex(e => e.UpdatedByUserId);   // FK index
				// Cascade: guidance means nothing without its page.
				entity.HasOne<ApplicationPage>().WithOne().HasForeignKey<ApplicationPageDoc>(e => e.ApplicationPageId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.SetNull);
			});
		}
	}
}
