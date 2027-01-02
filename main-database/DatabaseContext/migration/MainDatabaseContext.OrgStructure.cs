using Microsoft.EntityFrameworkCore;
using db_model.Companies;
using db_model.Assets;
using db_model.OrgStructure;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createOrgStructureModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<OrgUnitLevel>(entity =>
			{
				entity.ToTable("org_unit_level");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new OrgUnitLevel { Id = OrgUnitLevel.Corporate, Name = "Corporate" },
					new OrgUnitLevel { Id = OrgUnitLevel.Division, Name = "Division" },
					new OrgUnitLevel { Id = OrgUnitLevel.Region, Name = "Region" },
					new OrgUnitLevel { Id = OrgUnitLevel.Branch, Name = "Branch" },
					new OrgUnitLevel { Id = OrgUnitLevel.Department, Name = "Department" });
			});

			modelBuilder.Entity<OrgSettings>(entity =>
			{
				entity.ToTable("org_settings");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.CompanyId).IsUnique().HasDatabaseName("UX_org_settings_company");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<OrgUnit>(entity =>
			{
				entity.ToTable("org_unit", t =>
				{
					// Only the root is Corporate and every other unit has a parent; a unit is never its own parent.
					t.HasCheckConstraint("CK_org_unit_root_is_corporate", $"(\"ParentId\" IS NULL) = (\"OrgUnitLevelId\" = {OrgUnitLevel.Corporate})");
					t.HasCheckConstraint("CK_org_unit_not_own_parent", "\"ParentId\" <> \"Id\"");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(OrgUnitLimits.Name);
				entity.Property(e => e.Code).HasMaxLength(OrgUnitLimits.Code);
				entity.Property(e => e.Location).HasMaxLength(OrgUnitLimits.Location);
				entity.Property(e => e.Street).HasMaxLength(OrgUnitLimits.Street);
				entity.Property(e => e.City).HasMaxLength(OrgUnitLimits.City);
				entity.Property(e => e.State).HasMaxLength(OrgUnitLimits.State);
				entity.Property(e => e.Zip).HasMaxLength(OrgUnitLimits.Zip);
				// Sibling names compare case-insensitively in the database (shared collation), so the service uses a plain ==.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Name).UseCollation(CaseInsensitiveCollation);
				}
				// Named, because the filtered unique root index below is on the same column and EF would otherwise merge the two.
				entity.HasIndex(e => e.CompanyId, "IX_org_unit_CompanyId");   // FK index and the list query
				entity.HasIndex(e => e.ParentId);    // FK index and the "has children" check of a delete
				// Filtered: the root has a null parent, so a company has exactly one unit without a parent.
				entity.HasIndex(e => e.CompanyId, "UX_org_unit_root").IsUnique().HasFilter("\"ParentId\" IS NULL");
				// Filtered: a code is optional; units without one do not collide.
				entity.HasIndex(e => new { e.CompanyId, e.Code }).IsUnique().HasFilter("\"Code\" IS NOT NULL").HasDatabaseName("UX_org_unit_code");
				// Filtered: the root has no siblings. Name is on the case-insensitive collation.
				entity.HasIndex(e => new { e.CompanyId, e.ParentId, e.Name }).IsUnique().HasFilter("\"ParentId\" IS NOT NULL").HasDatabaseName("UX_org_unit_sibling_name");
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.ParentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnitLevel>().WithMany().HasForeignKey(e => e.OrgUnitLevelId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<OrgRole>(entity =>
			{
				entity.ToTable("org_role");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new OrgRole { Id = OrgRole.SystemAdmin, Name = "System Admin" },
					new OrgRole { Id = OrgRole.DivisionAdmin, Name = "Division Admin" },
					new OrgRole { Id = OrgRole.RegionAdmin, Name = "Region Admin" },
					new OrgRole { Id = OrgRole.BranchAdmin, Name = "Branch Admin" },
					new OrgRole { Id = OrgRole.Dispatcher, Name = "Dispatcher" },
					new OrgRole { Id = OrgRole.FleetManager, Name = "Fleet Manager" },
					new OrgRole { Id = OrgRole.Technician, Name = "Technician" },
					new OrgRole { Id = OrgRole.Driver, Name = "Driver" },
					new OrgRole { Id = OrgRole.Billing, Name = "Billing" },
					new OrgRole { Id = OrgRole.Viewer, Name = "Viewer" });
			});

			modelBuilder.Entity<User2OrgUnit>(entity =>
			{
				entity.ToTable("org_user2org_unit");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.IsMain).HasDefaultValue(false);   // the CLR default equals the database default, so no sentinel is needed
				entity.HasIndex(e => e.CompanyId);   // FK index and the list query
				entity.HasIndex(e => e.OrgUnitId);   // FK index and the "has members" check of a unit delete
				// One row per user, unit and role. It also serves the UserId FK (it starts with UserId).
				entity.HasIndex(e => new { e.UserId, e.OrgUnitId, e.OrgRoleId }).IsUnique().HasDatabaseName("UX_org_user2org_unit_assignment");
				// Filtered: exactly one main row per user per company. Also serves /api/org/me and the "has a main row" check.
				entity.HasIndex(e => new { e.CompanyId, e.UserId }).IsUnique().HasFilter("\"IsMain\"").HasDatabaseName("UX_org_user2org_unit_main");
				// All four FKs are Restrict (db-structure.md 13.1 says Cascade for link rows, but these rows are history): the unit one keeps a unit with
				// assignments from being deleted (step 5 Q1); users and companies are soft-deleted, never physically.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.OrgUnitId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgRole>().WithMany().HasForeignKey(e => e.OrgRoleId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<OrgTransferKind>(entity =>
			{
				entity.ToTable("org_transfer_kind");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new OrgTransferKind { Id = OrgTransferKind.Transfer, Name = "Transfer" },
					new OrgTransferKind { Id = OrgTransferKind.Loan, Name = "Loan" });
			});

			modelBuilder.Entity<OrgTransfer>(entity =>
			{
				entity.ToTable("org_transfer", t =>
				{
					t.HasCheckConstraint("CK_org_transfer_one_item", "(\"AssetId\" IS NULL) <> (\"UserId\" IS NULL)");
					t.HasCheckConstraint("CK_org_transfer_until_loan_only", $"\"Until\" IS NULL OR \"KindId\" = {OrgTransferKind.Loan}");
					t.HasCheckConstraint("CK_org_transfer_loan_has_until", $"\"KindId\" <> {OrgTransferKind.Loan} OR \"Until\" IS NOT NULL");
					t.HasCheckConstraint("CK_org_transfer_user_is_transfer", $"\"UserId\" IS NULL OR \"KindId\" = {OrgTransferKind.Transfer}");
					// Only an asset transfer may come from "no branch".
					t.HasCheckConstraint("CK_org_transfer_from_required", $"\"FromOrgUnitId\" IS NOT NULL OR (\"AssetId\" IS NOT NULL AND \"KindId\" = {OrgTransferKind.Transfer})");
					t.HasCheckConstraint("CK_org_transfer_return_fields", $"(\"ReturnedDate\" IS NULL) = (\"ReturnedByUserId\" IS NULL) AND (\"ReturnedDate\" IS NULL OR \"KindId\" = {OrgTransferKind.Loan})");
					t.HasCheckConstraint("CK_org_transfer_different_units", "\"FromOrgUnitId\" IS NULL OR \"FromOrgUnitId\" <> \"ToOrgUnitId\"");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Reason).HasMaxLength(OrgTransferLimits.Reason);
				// The company list, newest first (ORDER BY Id DESC reads it backwards). It also serves the CompanyId FK.
				entity.HasIndex(e => new { e.CompanyId, e.Id });
				// Filtered unique: at most one ACTIVE loan per asset (history rows are not limited). Also the lookup for "is this asset on loan" and the asset list's join.
				entity.HasIndex(e => e.AssetId, "UX_org_transfer_active_loan").IsUnique().HasFilter($"\"KindId\" = {OrgTransferKind.Loan} AND \"ReturnedDate\" IS NULL");
				// Plain AssetId index: the history of an asset (the filtered unique one cannot serve it) and the FK check.
				entity.HasIndex(e => e.AssetId, "IX_org_transfer_AssetId");
				entity.HasIndex(e => e.UserId);
				entity.HasIndex(e => e.FromOrgUnitId);   // the unit delete's HasTransfers check and the unit list's EXISTS
				entity.HasIndex(e => e.ToOrgUnitId);
				// All FKs are Restrict: these rows are history, and a unit that any row names must not be deleted. Users and companies are soft-deleted.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgTransferKind>().WithMany().HasForeignKey(e => e.KindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.FromOrgUnitId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.ToOrgUnitId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ReturnedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
