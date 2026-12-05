using Microsoft.EntityFrameworkCore;

using db_model.Missions;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// Ref tables are hand-filled like the other ref tables (no foreign key guards their ids), so they only get a key here.
		private void createMissionsModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<Mission>(entity =>
			{
				entity.ToTable("mission");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).IsRequired();
				entity.Property(e => e.JoinKey).IsRequired();
				// Join keys compare case-insensitively in the database (see CaseInsensitiveCollation), so the join lookup uses a plain ==.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.JoinKey).UseCollation(CaseInsensitiveCollation);
				}
				entity.HasIndex(e => e.JoinKey);
				// CompanyConsts.PublicCompanyId until the mission is started; starting gives it a company of its own.
				// Restrict: every draft mission points at the public company, which must never take them with it.
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasIndex(e => e.CompanyId);
				// "The user's active / creating mission" lookups in MissionService.
				entity.HasIndex(e => new { e.CreatorUserId, e.StatusId });
			});
			modelBuilder.Entity<MissionDetails>(entity =>
			{
				entity.ToTable("mission_details");
				entity.HasKey(e => e.MissionId);
				entity.Property(e => e.MissionId).ValueGeneratedNever();
				entity.HasOne<Mission>().WithOne().HasForeignKey<MissionDetails>(e => e.MissionId).OnDelete(DeleteBehavior.Cascade);
				entity.HasMany(e => e.Medias).WithOne().HasForeignKey(e => e.MissionId).OnDelete(DeleteBehavior.Cascade);
			});
			modelBuilder.Entity<MissionPrimaryTargetUser>(entity =>
			{
				entity.ToTable("mission_primary_target_user");
				entity.HasKey(e => e.MissionId);
				entity.Property(e => e.MissionId).ValueGeneratedNever();
				entity.HasOne<Mission>().WithOne().HasForeignKey<MissionPrimaryTargetUser>(e => e.MissionId).OnDelete(DeleteBehavior.Cascade);
			});
			modelBuilder.Entity<MissionUploadedMedia>(entity =>
			{
				entity.ToTable("mission_uploaded_media");
				entity.HasKey(e => new { e.MissionId, e.UploadedMediaId });
				entity.HasOne(e => e.Media).WithMany().HasForeignKey(e => e.UploadedMediaId);
			});
			modelBuilder.Entity<MissionUserFavorite>(entity =>
			{
				entity.ToTable("mission_user_favorite");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// One favorite row per owner/company/favorite; also serves the "my favorites in this company" lookup.
				entity.HasIndex(e => new { e.UserId, e.CompanyId, e.FavoriteUserId }).IsUnique();
			});
			modelBuilder.Entity<MissionStatus>(entity =>
			{
				entity.ToTable("mission_status");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
			});
			modelBuilder.Entity<MissionPrimaryTargetUserStatus>(entity =>
			{
				entity.ToTable("mission_primary_target_user_status");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
			});
		}
	}
}
