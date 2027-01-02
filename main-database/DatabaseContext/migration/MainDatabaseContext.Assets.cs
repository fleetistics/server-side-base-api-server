using Microsoft.EntityFrameworkCore;
using db_model.Assets;
using db_model.Companies;
using db_model.Gps;
using db_model.OrgStructure;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createAssetsModel(ModelBuilder modelBuilder)
		{

			modelBuilder.Entity<AssetType>(entity =>
			{
				entity.ToTable("asset_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetType { Id = AssetType.Vehicle, Name = "Vehicle" },
					new AssetType { Id = AssetType.Trailer, Name = "Trailer" },
					new AssetType { Id = AssetType.Equipment, Name = "Equipment" },
					new AssetType { Id = AssetType.MobileApp, Name = "Mobile App" },
					new AssetType { Id = AssetType.ThirdParty, Name = "3rd Party" },
					new AssetType { Id = AssetType.NonPowered, Name = "Asset (non-powered)" });
			});

			modelBuilder.Entity<AssetStatus>(entity =>
			{
				entity.ToTable("asset_status");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetStatus { Id = AssetStatus.Active, Name = "Active" },
					new AssetStatus { Id = AssetStatus.InShop, Name = "In Shop" },
					new AssetStatus { Id = AssetStatus.OutOfService, Name = "Out of Service" },
					new AssetStatus { Id = AssetStatus.Sold, Name = "Sold" },
					new AssetStatus { Id = AssetStatus.InStorage, Name = "In Storage" });
			});

			modelBuilder.Entity<AssetState>(entity =>
			{
				entity.ToTable("asset_state");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetState { Id = AssetState.Operational, Name = "Operational" },
					new AssetState { Id = AssetState.OutOfService, Name = "Out of Service" },
					new AssetState { Id = AssetState.EndOfLife, Name = "End of Life" });
			});

			modelBuilder.Entity<AssetOwnership>(entity =>
			{
				entity.ToTable("asset_ownership");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetOwnership { Id = AssetOwnership.Owned, Name = "Owned" },
					new AssetOwnership { Id = AssetOwnership.Leased, Name = "Leased" },
					new AssetOwnership { Id = AssetOwnership.Rented, Name = "Rented" },
					new AssetOwnership { Id = AssetOwnership.Loaner, Name = "Loaner" },
					new AssetOwnership { Id = AssetOwnership.SubContracted, Name = "Sub-contracted" });
			});

			modelBuilder.Entity<AssetMeterKind>(entity =>
			{
				entity.ToTable("asset_meter_kind");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetMeterKind { Id = AssetMeterKind.Odometer, Name = "Odometer" },
					new AssetMeterKind { Id = AssetMeterKind.EngineHours, Name = "Engine Hours" },
					new AssetMeterKind { Id = AssetMeterKind.Energy, Name = "Energy (kWh)" });
			});

			modelBuilder.Entity<AssetTurnoverKind>(entity =>
			{
				entity.ToTable("asset_turnover_kind");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetTurnoverKind { Id = AssetTurnoverKind.Distance, Name = "Distance" },
					new AssetTurnoverKind { Id = AssetTurnoverKind.Date, Name = "Date" },
					new AssetTurnoverKind { Id = AssetTurnoverKind.EngineHours, Name = "Engine Hours" });
			});

			modelBuilder.Entity<CompanyAsset>(entity =>
			{
				entity.ToTable("asset_company_asset", t =>
				{
					t.HasCheckConstraint("CK_asset_company_asset_year", $"\"Year\" IS NULL OR \"Year\" BETWEEN {CompanyAssetLimits.MinYear} AND {CompanyAssetLimits.MaxYear}");
					t.HasCheckConstraint("CK_asset_company_asset_vehicle_class", "\"VehicleClass\" IS NULL OR \"VehicleClass\" BETWEEN 1 AND 8");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.AssetCode).HasMaxLength(CompanyAssetLimits.AssetCode);
				entity.Property(e => e.Make).HasMaxLength(CompanyAssetLimits.Make);
				entity.Property(e => e.Model).HasMaxLength(CompanyAssetLimits.Model);
				entity.Property(e => e.Trim).HasMaxLength(CompanyAssetLimits.Trim);
				entity.Property(e => e.BodyType).HasMaxLength(CompanyAssetLimits.BodyType);
				entity.Property(e => e.Color).HasMaxLength(CompanyAssetLimits.Color);
				entity.Property(e => e.Vin).HasMaxLength(CompanyAssetLimits.Vin);
				entity.Property(e => e.Plate).HasMaxLength(CompanyAssetLimits.Plate);
				entity.Property(e => e.PlateState).HasMaxLength(CompanyAssetLimits.PlateState);
				entity.Property(e => e.Vendor).HasMaxLength(CompanyAssetLimits.Vendor);
				entity.Property(e => e.EngineMake).HasMaxLength(CompanyAssetLimits.EngineMake);
				entity.Property(e => e.EngineModel).HasMaxLength(CompanyAssetLimits.EngineModel);
				entity.Property(e => e.EngineSerial).HasMaxLength(CompanyAssetLimits.EngineSerial);
				entity.Property(e => e.Transmission).HasMaxLength(CompanyAssetLimits.Transmission);
				entity.Property(e => e.Drivetrain).HasMaxLength(CompanyAssetLimits.Drivetrain);
				entity.Property(e => e.FuelType).HasMaxLength(CompanyAssetLimits.FuelType);
				entity.Property(e => e.TireFront).HasMaxLength(CompanyAssetLimits.TireFront);
				entity.Property(e => e.TireRear).HasMaxLength(CompanyAssetLimits.TireRear);
				entity.Property(e => e.Spare).HasMaxLength(CompanyAssetLimits.Spare);
				entity.Property(e => e.TrackSize).HasMaxLength(CompanyAssetLimits.TrackSize);
				entity.Property(e => e.TireManufacturer).HasMaxLength(CompanyAssetLimits.TireManufacturer);
				entity.Property(e => e.TireMake).HasMaxLength(CompanyAssetLimits.TireMake);
				entity.Property(e => e.TireModel).HasMaxLength(CompanyAssetLimits.TireModel);
				entity.Property(e => e.Notes).HasMaxLength(CompanyAssetLimits.Notes);
				entity.Property(e => e.AcquisitionCost).HasPrecision(12, 2);
				entity.Property(e => e.PurchasePrice).HasPrecision(12, 2);
				entity.Property(e => e.MonthlyPayment).HasPrecision(12, 2);
				entity.Property(e => e.MonthlyLeasePayment).HasPrecision(12, 2);
				entity.Property(e => e.PhotoFileName).HasMaxLength(50);
				entity.HasOne<AssetState>().WithMany().HasForeignKey(e => e.StateId).OnDelete(DeleteBehavior.Restrict);
				// The code compares case-insensitively in the database (shared collation), so the service uses a plain ==. The unique index below starts with CompanyId.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.AssetCode).UseCollation(CaseInsensitiveCollation);
				}
				entity.HasIndex(e => new { e.CompanyId, e.AssetCode }).IsUnique().HasDatabaseName("UX_asset_company_asset_code");
				// Filtered: an asset may have no device. At most one asset per device.
				entity.HasIndex(e => e.GpsDeviceId).IsUnique().HasFilter("\"GpsDeviceId\" IS NOT NULL").HasDatabaseName("UX_asset_company_asset_gps_device");
				entity.HasIndex(e => e.OrgUnitId);   // FK index; "does the unit hold assets" (unit list, delete, re-level)
				// All FKs are Restrict: assets are never deleted; companies, users and devices are soft-deleted; a unit that holds assets can only be deactivated.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<OrgUnit>().WithMany().HasForeignKey(e => e.OrgUnitId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<GpsDevice>().WithMany().HasForeignKey(e => e.GpsDeviceId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AssetType>().WithMany().HasForeignKey(e => e.AssetTypeId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AssetStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AssetOwnership>().WithMany().HasForeignKey(e => e.OwnershipId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AssetMeterKind>().WithMany().HasForeignKey(e => e.PrimaryMeterKindId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<AssetTurnoverKind>().WithMany().HasForeignKey(e => e.TurnoverKindId).OnDelete(DeleteBehavior.Restrict);
				// Cascade: the accessory rows are an owned child that means nothing without their asset.
				entity.HasMany(e => e.Accessories).WithOne().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Cascade);
				// Cascade: a warranty is an owned child of its asset (assets are never deleted in practice).
				entity.HasMany(e => e.Warranties).WithOne().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<AssetWarrantyType>(entity =>
			{
				entity.ToTable("asset_warranty_type");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedNever();   // the Id is the constant's value
				entity.Property(e => e.Name).HasMaxLength(30);
				entity.HasData(
					new AssetWarrantyType { Id = AssetWarrantyType.BumperToBumper, Name = "Bumper to Bumper" },
					new AssetWarrantyType { Id = AssetWarrantyType.Powertrain, Name = "Powertrain" },
					new AssetWarrantyType { Id = AssetWarrantyType.Standard, Name = "Standard Warranty" },
					new AssetWarrantyType { Id = AssetWarrantyType.Extended, Name = "Extended Warranty" },
					new AssetWarrantyType { Id = AssetWarrantyType.Emissions, Name = "Emissions" },
					new AssetWarrantyType { Id = AssetWarrantyType.CorrosionRust, Name = "Corrosion / Rust" },
					new AssetWarrantyType { Id = AssetWarrantyType.HybridEvBattery, Name = "Hybrid / EV Battery" },
					new AssetWarrantyType { Id = AssetWarrantyType.Engine, Name = "Engine" },
					new AssetWarrantyType { Id = AssetWarrantyType.ComponentParts, Name = "Component / Parts" },
					new AssetWarrantyType { Id = AssetWarrantyType.ServiceContract, Name = "Service Contract" },
					new AssetWarrantyType { Id = AssetWarrantyType.Other, Name = "Other" });
			});

			modelBuilder.Entity<AssetWarranty>(entity =>
			{
				entity.ToTable("asset_warranty", t =>
				{
					t.HasCheckConstraint("CK_asset_warranty_expiry_meters", "\"ExpiryMeters\" IS NULL OR \"ExpiryMeters\" > 0");
					t.HasCheckConstraint("CK_asset_warranty_expiry_engine_seconds", "\"ExpiryEngineSeconds\" IS NULL OR \"ExpiryEngineSeconds\" > 0");
					t.HasCheckConstraint("CK_asset_warranty_dates", "\"StartDate\" IS NULL OR \"ExpiryDate\" IS NULL OR \"StartDate\" <= \"ExpiryDate\"");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Provider).HasMaxLength(AssetWarrantyLimits.Provider);
				entity.Property(e => e.PolicyNumber).HasMaxLength(AssetWarrantyLimits.PolicyNumber);
				entity.Property(e => e.Notes).HasMaxLength(AssetWarrantyLimits.Notes);
				// The FK index and the only access path (by asset).
				entity.HasIndex(e => e.CompanyAssetId).HasDatabaseName("IX_asset_warranty_CompanyAssetId");
				entity.HasOne<AssetWarrantyType>().WithMany().HasForeignKey(e => e.WarrantyTypeId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<CompanyAssetAccessory>(entity =>
			{
				entity.ToTable("asset_company_asset_accessory");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(CompanyAssetLimits.AccessoryName);
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Name).UseCollation(CaseInsensitiveCollation);
				}
				// Also the FK index (it starts with AssetId).
				entity.HasIndex(e => new { e.AssetId, e.Name }).IsUnique().HasDatabaseName("UX_asset_company_asset_accessory_name");
			});

			modelBuilder.Entity<AccessoryCatalogItem>(entity =>
			{
				entity.ToTable("asset_accessory_catalog_item");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(CompanyAssetLimits.AccessoryName);
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Name).UseCollation(CaseInsensitiveCollation);
				}
				entity.HasIndex(e => new { e.CompanyId, e.Name }).IsUnique().HasDatabaseName("UX_asset_accessory_catalog_item_name");
				// Cascade: per-company setting rows.
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<AccessoryCatalogState>(entity =>
			{
				entity.ToTable("asset_accessory_catalog_state");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();   // shared primary key with the company
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Cascade);
			});
		}
	}
}
