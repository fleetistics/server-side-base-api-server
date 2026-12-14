using Microsoft.EntityFrameworkCore;

using db_model.Companies;
using db_model.Gps;
using db_model.UserManagement;
using exs.modelCommons.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		/// <summary>Non-deterministic ICU collation that ignores case (and nothing else).</summary>
		public const string CaseInsensitiveCollation = "case_insensitive";

		private void createUserModel(ModelBuilder modelBuilder)
		{
			// User names compare case-insensitively in the database itself ("Bob" == "bob"), so queries use a plain
			// == and the index below serves them. The collation is non-deterministic, which PostgreSQL before 18
			// refuses in LIKE: pattern matches on UserName must name a deterministic collation explicitly.
			// PostgreSQL only - other providers (SQLite in the unit tests) keep their default comparison.
			if (Database.IsNpgsql())
			{
				modelBuilder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu", deterministic: false);
			}

			modelBuilder.Entity<User>(entity =>
			{
				entity.ToTable("user");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.UserName).UseCollation(CaseInsensitiveCollation);
				}
				// Not unique: only Active users hold a name, an Inactive account may share it with a newer one.
				entity.HasIndex(e => e.UserName);
				// The company map context (companyMapContext_spec.md section 9): the member list and the changed-since query.
				entity.HasIndex(e => new { e.CompanyId, e.StatusId });
				entity.HasIndex(e => new { e.CompanyId, e.LatestUpdate });

				entity.HasOne(e => e.AvatarImage).WithMany().HasForeignKey(e => e.AvatarImageId);
                entity.HasOne(e => e.GovIDImage).WithMany().HasForeignKey(e => e.GovIDImageId);
                // Shared primary key one-to-one: UserLocationPrivacy.UserId is both its own PK
                // and the FK back to User.Id (configured below on the UserLocationPrivacy side).
                entity.HasOne(e => e.LocationPrivacy).WithOne().HasForeignKey<UserLocationPrivacy>(p => p.UserId);
                // Every user has a current company (CompanyConsts.PublicCompanyId when they have no other).
                entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
            });
            // user_session itself is mapped by CommonModelBuilder (called before this); only the company FK is this database's.
            modelBuilder.Entity<UserSession>()
                .HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<UserStatus>(entity =>
            {
                entity.ToTable("user_status");
                entity.HasKey(e => new { e.Id });
            });
            modelBuilder.Entity<UserSource>(entity =>
            {
                entity.ToTable("user_source");
                entity.HasKey(e => new { e.Id });
            });
            //modelBuilder.Entity<UserSession>(entity =>
            //{
            //    entity.ToTable("user_session");
            //    entity.HasKey(e => new { e.Id });
            //    entity.Property(e => e.Id).ValueGeneratedOnAdd();
            //    entity.ComplexProperty(e => e.Token);
            //    entity.ComplexProperty(e => e.ClientInfo);
            //    entity.HasOne<MobileGpsDevice>().WithMany().HasForeignKey(e => e.MobileGpsDeviceId).IsRequired(false);
            //    //entity.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
            //});
            //modelBuilder.Entity<UserSessionStatus>(entity =>
            //{
            //    entity.ToTable("user_session_status");
            //    entity.HasKey(e => new { e.Id });
            //});
            //modelBuilder.Entity<UserSessionSource>(entity =>
            //{
            //    entity.ToTable("user_session_source");
            //    entity.HasKey(e => new { e.Id });
            //});
            modelBuilder.Entity<UserLocationPrivacy>(entity =>
            {
                entity.ToTable("user_location_privacy");
                entity.HasKey(e => e.UserId);
                entity.Property(e => e.UserId).ValueGeneratedNever();
            });
            modelBuilder.Entity<UserPasswordResetKey>(entity =>
            {
                entity.ToTable("user_password_reset_key");
                entity.HasKey(e => e.KeyHash);
                entity.Property(e => e.KeyHash).HasMaxLength(64).ValueGeneratedNever();
                entity.HasIndex(e => e.UserId);
                entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<UserSettings>(entity =>
            {
                entity.ToTable("user_settings");
                entity.HasKey(e => new { e.Id });
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                // Step 4: company default rows (UserId null, CompanyId set).
                entity.HasIndex(e => e.CompanyId);
                entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<UserEmergencyAlertStatus>(entity =>
            {
                entity.ToTable("user_emergency_alert_status");
                entity.HasKey(e => new { e.Id });
            });
            modelBuilder.Entity<UserEmergencyAlert>(entity =>
            {
                entity.ToTable("user_emergency_alert");
                entity.HasKey(e => new { e.Id });
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
            });
        }
	}
}
