using Microsoft.EntityFrameworkCore;

using db_model.Companies;
using db_model.MapIcons;
using db_model.UserManagement;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		// The map icon library and which icon the map draws for what (companyMapIcons_spec.md). Table prefix: map_icon.
		private void createMapIconsModel(ModelBuilder modelBuilder)
		{
			// ---- Refs (seeded here, see db-structure.md section 6.4). Ids are the constants of the classes. ----

			modelBuilder.Entity<MapIconStatus>(entity =>
			{
				entity.ToTable("map_icon_status");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(50);
				entity.HasData(
					new MapIconStatus { Id = MapIconStatus.Active, Name = "Active" },
					new MapIconStatus { Id = MapIconStatus.Hidden, Name = "Hidden" });
			});

			modelBuilder.Entity<MapIconColor>(entity =>
			{
				entity.ToTable("map_icon_color");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Key).HasMaxLength(30);
				entity.Property(e => e.Name).HasMaxLength(50);
				entity.Property(e => e.Hex).HasMaxLength(7);
				entity.HasIndex(e => e.Key).IsUnique().HasDatabaseName("UX_map_icon_color_key");
				entity.HasData(
					new MapIconColor { Id = MapIconColor.Blue, Key = "blue", Name = "Blue", Hex = "#1565c0", SortOrder = 1 },
					new MapIconColor { Id = MapIconColor.Orange, Key = "orange", Name = "Orange", Hex = "#ef7d00", SortOrder = 2 },
					new MapIconColor { Id = MapIconColor.Red, Key = "red", Name = "Red", Hex = "#d32f2f", SortOrder = 3 },
					new MapIconColor { Id = MapIconColor.Black, Key = "black", Name = "Black", Hex = "#111111", SortOrder = 4 });
			});

			modelBuilder.Entity<MapIconCategory>(entity =>
			{
				entity.ToTable("map_icon_category");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Key).HasMaxLength(30);
				entity.Property(e => e.Name).HasMaxLength(50);
				entity.HasIndex(e => e.Key).IsUnique().HasDatabaseName("UX_map_icon_category_key");
				// IconSize, AnchorX and AnchorY are null for a category the map does not draw (Road, Controls): it only groups the library.
				entity.HasData(
					new MapIconCategory { Id = MapIconCategory.Assets, Key = "assets", Name = "Assets", SortOrder = 2, IconSize = 32, AnchorX = 0.5, AnchorY = 0.5 },
					new MapIconCategory { Id = MapIconCategory.AssetAlert, Key = "asset_alert", Name = "Alerts", SortOrder = 3, IconSize = 24, AnchorX = 0.5, AnchorY = 0.5 },
					new MapIconCategory { Id = MapIconCategory.Weather, Key = "weather", Name = "Weather", SortOrder = 1, IconSize = 32, AnchorX = 0.5, AnchorY = 0.5 },
					new MapIconCategory { Id = MapIconCategory.Road, Key = "road", Name = "Road, HOS & other", SortOrder = 4 },
					new MapIconCategory { Id = MapIconCategory.Controls, Key = "controls", Name = "Map controls & app", SortOrder = 5 });
			});

			modelBuilder.Entity<MapIconKind>(entity =>
			{
				entity.ToTable("map_icon_kind");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Key).HasMaxLength(50);
				entity.Property(e => e.Name).HasMaxLength(100);
				// Lets an assignment's (KindId, CategoryId) pair be a foreign key, so a kind of another category can't be chosen.
				entity.HasAlternateKey(e => new { e.Id, e.CategoryId }).HasName("AK_map_icon_kind_id_category");
				entity.HasIndex(e => new { e.CategoryId, e.Key }).IsUnique().HasDatabaseName("UX_map_icon_kind_category_key");
				entity.HasOne<MapIconCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasData(
					new MapIconKind { Id = MapIconKind.Phone, CategoryId = MapIconCategory.Assets, Key = "phone", Name = "Phone", SortOrder = 1 },
					new MapIconKind { Id = MapIconKind.Car, CategoryId = MapIconCategory.Assets, Key = "car", Name = "Car", SortOrder = 2 },
					new MapIconKind { Id = MapIconKind.Pickup, CategoryId = MapIconCategory.Assets, Key = "pickup", Name = "Pickup", SortOrder = 3 },
					new MapIconKind { Id = MapIconKind.Truck, CategoryId = MapIconCategory.Assets, Key = "truck", Name = "Truck", SortOrder = 4 },
					new MapIconKind { Id = MapIconKind.Van, CategoryId = MapIconCategory.Assets, Key = "van", Name = "Van", SortOrder = 5 },
					new MapIconKind { Id = MapIconKind.Bus, CategoryId = MapIconCategory.Assets, Key = "bus", Name = "Bus", SortOrder = 6 },
					new MapIconKind { Id = MapIconKind.Motorcycle, CategoryId = MapIconCategory.Assets, Key = "motorcycle", Name = "Motorcycle", SortOrder = 7 },
					new MapIconKind { Id = MapIconKind.Trailer, CategoryId = MapIconCategory.Assets, Key = "trailer", Name = "Trailer", SortOrder = 8 },
					new MapIconKind { Id = MapIconKind.Equipment, CategoryId = MapIconCategory.Assets, Key = "equipment", Name = "Equipment", SortOrder = 9 },
					new MapIconKind { Id = MapIconKind.Other, CategoryId = MapIconCategory.Assets, Key = "other", Name = "Other", SortOrder = 10 },
					new MapIconKind { Id = MapIconKind.LowBattery, CategoryId = MapIconCategory.AssetAlert, Key = "low_battery", Name = "Low battery", SortOrder = 1 },
					new MapIconKind { Id = MapIconKind.EngineFault, CategoryId = MapIconCategory.AssetAlert, Key = "engine_fault", Name = "Engine fault", SortOrder = 2 });
				// The weather category: one kind per weather alert kind (200 + its id), see MapIconWeatherCatalog.
				entity.HasData(MapIconWeatherCatalog.Kinds.Select(k => new MapIconKind
				{
					Id = MapIconWeatherCatalog.KindId(k.AlertKindId), CategoryId = MapIconCategory.Weather, Key = k.Key, Name = k.Name, SortOrder = k.AlertKindId,
				}));
			});

			modelBuilder.Entity<MapIconState>(entity =>
			{
				entity.ToTable("map_icon_state");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Key).HasMaxLength(50);
				entity.Property(e => e.Name).HasMaxLength(100);
				entity.HasAlternateKey(e => new { e.Id, e.CategoryId }).HasName("AK_map_icon_state_id_category");
				entity.HasIndex(e => new { e.CategoryId, e.Key }).IsUnique().HasDatabaseName("UX_map_icon_state_category_key");
				entity.HasOne<MapIconCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasData(
					new MapIconState { Id = MapIconState.Moving, CategoryId = MapIconCategory.Assets, Key = "moving", Name = "Moving", SortOrder = 1 },
					new MapIconState { Id = MapIconState.Idle, CategoryId = MapIconCategory.Assets, Key = "idle", Name = "Idle", SortOrder = 2 },
					new MapIconState { Id = MapIconState.Parked, CategoryId = MapIconCategory.Assets, Key = "parked", Name = "Parked", SortOrder = 3 },
					new MapIconState { Id = MapIconState.Offline, CategoryId = MapIconCategory.Assets, Key = "offline", Name = "Offline", SortOrder = 4 });
				// The weather category: one state per weather alert level (200 + its id).
				entity.HasData(MapIconWeatherCatalog.Levels.Select(l => new MapIconState
				{
					Id = MapIconWeatherCatalog.StateId(l.LevelId), CategoryId = MapIconCategory.Weather, Key = l.Key, Name = l.Name, SortOrder = l.LevelId,
				}));
			});

			modelBuilder.Entity<MapIconChangeAction>(entity =>
			{
				entity.ToTable("map_icon_change_action");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedNever();
				entity.Property(e => e.Name).HasMaxLength(50);
				entity.HasData(
					new MapIconChangeAction { Id = MapIconChangeAction.ImportPack, Name = "Import pack" },
					new MapIconChangeAction { Id = MapIconChangeAction.IconCreated, Name = "Icon created" },
					new MapIconChangeAction { Id = MapIconChangeAction.Renamed, Name = "Renamed" },
					new MapIconChangeAction { Id = MapIconChangeAction.Retagged, Name = "Tags changed" },
					new MapIconChangeAction { Id = MapIconChangeAction.MovedCategory, Name = "Moved to another category" },
					new MapIconChangeAction { Id = MapIconChangeAction.Hidden, Name = "Hidden" },
					new MapIconChangeAction { Id = MapIconChangeAction.Unhidden, Name = "Shown again" },
					new MapIconChangeAction { Id = MapIconChangeAction.FileReplaced, Name = "File replaced" },
					new MapIconChangeAction { Id = MapIconChangeAction.AssignmentSet, Name = "Assignment set" },
					new MapIconChangeAction { Id = MapIconChangeAction.AssignmentReset, Name = "Assignment reset to default" },
					new MapIconChangeAction { Id = MapIconChangeAction.FilesReset, Name = "Files reset to library" });
			});

			// ---- The library ----

			modelBuilder.Entity<MapIcon>(entity =>
			{
				entity.ToTable("map_icon");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Code).HasMaxLength(MapIconLimits.CodeMaxLength);
				entity.Property(e => e.Name).HasMaxLength(MapIconLimits.NameMaxLength);
				entity.Property(e => e.Tags).HasMaxLength(MapIconLimits.TagsMaxLength);
				// Names compare case-insensitively in the database (see CaseInsensitiveCollation), so "name taken in this category" is a plain ==.
				if (Database.IsNpgsql())
				{
					entity.Property(e => e.Name).UseCollation(CaseInsensitiveCollation);
				}
				entity.HasIndex(e => e.Code).IsUnique().HasDatabaseName("UX_map_icon_code");
				// The name is deliberately not unique (the supplied pack has repeated names), the code is the key.
				entity.HasIndex(e => new { e.CategoryId, e.Name });
				entity.HasIndex(e => e.StatusId);
				entity.HasOne<MapIconCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIconStatus>().WithMany().HasForeignKey(e => e.StatusId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<MapIconFile>(entity =>
			{
				entity.ToTable("map_icon_file");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileKey).HasMaxLength(80);
				entity.Property(e => e.OriginalFileName).HasMaxLength(MapIconLimits.OriginalFileNameMaxLength);
				entity.Property(e => e.PreviewKey).HasMaxLength(80);
				entity.Property(e => e.LibraryFileKey).HasMaxLength(80);
				entity.Property(e => e.LibraryPreviewKey).HasMaxLength(80);
				entity.Property(e => e.LibraryOriginalFileName).HasMaxLength(MapIconLimits.OriginalFileNameMaxLength);
				entity.HasIndex(e => new { e.IconId, e.ColorId }).IsUnique().HasDatabaseName("UX_map_icon_file_icon_color");
				// The files endpoint and the cleanup of unreferenced files look a file up by its key; the same bytes can be shared, so not unique.
				entity.HasIndex(e => e.FileKey);
				entity.HasOne<MapIcon>().WithMany().HasForeignKey(e => e.IconId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<MapIconColor>().WithMany().HasForeignKey(e => e.ColorId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			// ---- What is drawn for what ----

			modelBuilder.Entity<MapIconAssignment>(entity =>
			{
				entity.ToTable("map_icon_assignment");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ParamsJson).HasColumnType("jsonb");
				// One row per slot: the unique index UX_map_icon_assignment_slot is created by hand in the MapIcons migration, as an expression
				// index on (COALESCE(CompanyId, 0), CategoryId, COALESCE(KindId, 0), COALESCE(StateId, 0)). A null company, kind or state
				// counts as a value of its own, so there is exactly one platform default per (category, kind, state) and one row per company
				// and slot. EF cannot model an expression index, and NULLS NOT DISTINCT would need PostgreSQL 15 or later.
				entity.HasIndex(e => e.IconId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<MapIconCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
				// (KindId, CategoryId) and (StateId, CategoryId) must exist together, so a kind or state of another category is refused by the database.
				// A null KindId or StateId is not checked (PostgreSQL's default MATCH SIMPLE), which is the "any" case.
				entity.HasOne<MapIconKind>().WithMany().HasForeignKey(e => new { e.KindId, e.CategoryId }).HasPrincipalKey(k => new { k.Id, k.CategoryId }).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIconState>().WithMany().HasForeignKey(e => new { e.StateId, e.CategoryId }).HasPrincipalKey(s => new { s.Id, s.CategoryId }).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIcon>().WithMany().HasForeignKey(e => e.IconId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIconColor>().WithMany().HasForeignKey(e => e.ColorId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<MapIconConfigVersion>(entity =>
			{
				entity.ToTable("map_icon_config_version");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// At most one row per company and one for the platform (null company), see the class comment: the unique index
				// UX_map_icon_config_version_company is created by hand in the MapIcons migration, on COALESCE(CompanyId, 0).
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Cascade);
			});

			// ---- History ----

			modelBuilder.Entity<MapIconChangeLog>(entity =>
			{
				entity.ToTable("map_icon_change_log");
				entity.HasKey(e => e.Id);
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Details).HasColumnType("jsonb");
				entity.HasIndex(e => e.CreationDate);
				entity.HasIndex(e => new { e.CompanyId, e.CreationDate });
				entity.HasIndex(e => e.IconId);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIconChangeAction>().WithMany().HasForeignKey(e => e.ActionId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIcon>().WithMany().HasForeignKey(e => e.IconId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<MapIconColor>().WithMany().HasForeignKey(e => e.ColorId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
