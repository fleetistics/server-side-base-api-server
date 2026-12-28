using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createFleetManagementModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<FleetGroup>(entity =>
			{
				var colors = string.Join(", ", FleetGroupColors.All.Select(c => $"'{c}'"));
				entity.ToTable("fleet_group", t => t.HasCheckConstraint("CK_fleet_group_color", $"\"Color\" IN ({colors})"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(FleetGroupLimits.Name);
				entity.Property(e => e.Description).HasMaxLength(FleetGroupLimits.Description);
				entity.Property(e => e.Color).HasMaxLength(FleetGroupLimits.Color);
				entity.HasIndex(e => e.CompanyId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetGroup2CompanyAsset>(entity =>
			{
				entity.ToTable("fleet_group2company_asset");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// Stricter than the usual unique pair index on a link table: an asset is in at most one group, also for simultaneous moves.
				// The assign upsert names this column in ON CONFLICT.
				entity.HasIndex(e => e.CompanyAssetId).IsUnique().HasDatabaseName("UX_fleet_group2company_asset_asset");
				entity.HasIndex(e => e.FleetGroupId);
				entity.HasOne<FleetGroup>().WithMany().HasForeignKey(e => e.FleetGroupId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
			});
			modelBuilder.Entity<FleetGeofence>(entity =>
			{
				entity.ToTable("fleet_geofence", t =>
				{
					t.HasCheckConstraint("CK_fleet_geofence_type", "\"TypeId\" BETWEEN 1 AND 5");
					t.HasCheckConstraint("CK_fleet_geofence_alert_on", "\"AlertOnId\" BETWEEN 1 AND 4");
					t.HasCheckConstraint("CK_fleet_geofence_applies_to", "\"AppliesToId\" BETWEEN 1 AND 3");
					t.HasCheckConstraint("CK_fleet_geofence_shape",
						"(\"ShapeId\" = 1 AND \"Center\" IS NOT NULL AND \"RadiusMeters\" IS NOT NULL AND \"Area\" IS NULL) OR " +
						"(\"ShapeId\" = 2 AND \"Area\" IS NOT NULL AND \"Center\" IS NULL AND \"RadiusMeters\" IS NULL)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Name).HasMaxLength(FleetGeofenceLimits.Name);
				entity.Property(e => e.Center).HasColumnType("geometry (Point, 4326)");
				entity.Property(e => e.Area).HasColumnType("geometry (Polygon, 4326)");
				entity.HasIndex(e => e.CompanyId);
				entity.HasIndex(e => e.FleetGroupId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				// Deleting a group must keep working: the zone then applies to no asset.
				entity.HasOne<FleetGroup>().WithMany().HasForeignKey(e => e.FleetGroupId).OnDelete(DeleteBehavior.SetNull);
			});

			modelBuilder.Entity<FleetGeofence2CompanyAsset>(entity =>
			{
				entity.ToTable("fleet_geofence2company_asset");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.GeofenceId, e.CompanyAssetId }).IsUnique();
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasOne<FleetGeofence>().WithMany().HasForeignKey(e => e.GeofenceId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<FleetGeofenceState>(entity =>
			{
				entity.ToTable("fleet_geofence_state");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				// The detector's ON CONFLICT names these columns.
				entity.HasIndex(e => new { e.GeofenceId, e.CompanyAssetId }).IsUnique();
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasIndex(e => e.GpsDeviceId);
				entity.HasOne<FleetGeofence>().WithMany().HasForeignKey(e => e.GeofenceId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<GpsDevice>().WithMany().HasForeignKey(e => e.GpsDeviceId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<FleetGeofenceAssetPosition>(entity =>
			{
				entity.ToTable("fleet_geofence_asset_position");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.CompanyAssetId).IsUnique();
				entity.HasIndex(e => e.GpsDeviceId);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<GpsDevice>().WithMany().HasForeignKey(e => e.GpsDeviceId).OnDelete(DeleteBehavior.Cascade);
			});

			modelBuilder.Entity<FleetGeofenceEvent>(entity =>
			{
				entity.ToTable("fleet_geofence_event", t => t.HasCheckConstraint("CK_fleet_geofence_event_direction", "\"DirectionId\" IN (1, 2)"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.GeofenceName).HasMaxLength(FleetGeofenceLimits.Name);
				// Each crossing once, however many servers run.
				entity.HasIndex(e => new { e.GeofenceId, e.CompanyAssetId, e.EventDate }).IsUnique().HasDatabaseName("UX_fleet_geofence_event_crossing");
				entity.HasIndex(e => new { e.CompanyId, e.EventDate });
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasIndex(e => e.DriverUserId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<FleetGeofence>().WithMany().HasForeignKey(e => e.GeofenceId).OnDelete(DeleteBehavior.SetNull);
				entity.HasOne<CompanyAsset>().WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
			});
			modelBuilder.Entity<FleetTechnicianProfile>(entity =>
			{
				entity.ToTable("fleet_technician_profile", t =>
				{
					t.HasCheckConstraint("CK_fleet_technician_profile_rating", $"\"RatingId\" BETWEEN {TechnicianRating.Beginner} AND {TechnicianRating.Advanced}");
					t.HasCheckConstraint("CK_fleet_technician_profile_qualifications",
						$"\"QualificationIds\" <@ ARRAY[{string.Join(',', Enumerable.Range(1, TechnicianQualification.Max))}]::smallint[]");
					t.HasCheckConstraint("CK_fleet_technician_profile_rate", "\"HourlyRate\" >= 0");
					t.HasCheckConstraint("CK_fleet_technician_profile_clock", $"\"ClockStatusId\" BETWEEN {TechnicianClockStatus.In} AND {TechnicianClockStatus.Out}");
					t.HasCheckConstraint("CK_fleet_technician_profile_time_off",
						"(\"TimeOffFrom\" IS NULL) = (\"TimeOffTo\" IS NULL) AND (\"TimeOffTo\" IS NULL OR \"TimeOffTo\" >= \"TimeOffFrom\")");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.EmployeeNumber).HasMaxLength(TechnicianLimits.EmployeeNumber);
				entity.Property(e => e.JobTitle).HasMaxLength(TechnicianLimits.JobTitle);
				entity.Property(e => e.Certifications).HasMaxLength(TechnicianLimits.Certifications);
				entity.Property(e => e.Manager).HasMaxLength(TechnicianLimits.Manager);
				entity.Property(e => e.HourlyRate).HasPrecision(10, 2);
				entity.HasIndex(e => new { e.CompanyId, e.UserId }).IsUnique().HasDatabaseName("UX_fleet_technician_profile_company_user");
				entity.HasIndex(e => e.UserId);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetWorkOrder>(entity =>
			{
				entity.ToTable("fleet_work_order", t =>
				{
					t.HasCheckConstraint("CK_fleet_work_order_status", $"\"StatusId\" BETWEEN 1 AND {WorkOrderStatus.Max}");
					t.HasCheckConstraint("CK_fleet_work_order_priority", $"\"PriorityId\" BETWEEN 1 AND {WorkOrderPriority.Max}");
					t.HasCheckConstraint("CK_fleet_work_order_source", $"\"SourceId\" BETWEEN 1 AND {WorkOrderSource.Max}");
					t.HasCheckConstraint("CK_fleet_work_order_category", $"\"CategoryId\" BETWEEN 1 AND {WorkOrderCategory.Max}");
					t.HasCheckConstraint("CK_fleet_work_order_repair_type", $"\"RepairTypeId\" BETWEEN 1 AND {WorkOrderRepairType.Max}");
					t.HasCheckConstraint("CK_fleet_work_order_location", $"\"ServiceLocationId\" BETWEEN 1 AND {WorkOrderServiceLocation.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Title).HasMaxLength(WorkOrderLimits.Title);
				entity.Property(e => e.Vendor).HasMaxLength(WorkOrderLimits.Vendor);
				entity.Property(e => e.PoNumber).HasMaxLength(WorkOrderLimits.PoNumber);
				entity.Property(e => e.Description).HasMaxLength(WorkOrderLimits.Description);
				entity.Property(e => e.DtcCodes).HasMaxLength(WorkOrderLimits.DtcCodes);
				entity.Property(e => e.CompletionNotes).HasMaxLength(WorkOrderLimits.CompletionNotes);
				entity.Property(e => e.EstimatedHours).HasPrecision(8, 2);
				entity.Property(e => e.ActualHours).HasPrecision(8, 2);
				entity.Property(e => e.EstimatedParts).HasPrecision(12, 2);
				entity.Property(e => e.EstimatedLabor).HasPrecision(12, 2);
				entity.Property(e => e.ActualParts).HasPrecision(12, 2);
				entity.Property(e => e.ActualLabor).HasPrecision(12, 2);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.StatusId });
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasIndex(e => e.AssigneeUserId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne(e => e.CompanyAsset).WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetWorkOrderCounter>(entity =>
			{
				entity.ToTable("fleet_work_order_counter");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetWorkOrderStatusChange>(entity =>
			{
				entity.ToTable("fleet_work_order_status_change");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.WorkOrderId, e.ChangedDate });
				entity.HasOne<FleetWorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetWorkOrderOutOfService>(entity =>
			{
				entity.ToTable("fleet_work_order_out_of_service");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.WorkOrderId);
				entity.HasIndex(e => e.WorkOrderId, "UX_fleet_work_order_out_of_service_open").IsUnique().HasFilter("\"EndDate\" IS NULL");
				entity.HasOne<FleetWorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.StartedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.EndedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetWorkOrderPhoto>(entity =>
			{
				entity.ToTable("fleet_work_order_photo");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(WorkOrderLimits.PhotoFileName);
				entity.Property(e => e.OriginalName).HasMaxLength(WorkOrderLimits.PhotoName);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasIndex(e => e.WorkOrderId);
				entity.HasOne<FleetWorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetServiceSchedule>(entity =>
			{
				entity.ToTable("fleet_service_schedule", t =>
				{
					t.HasCheckConstraint("CK_fleet_service_schedule_priority", $"\"PriorityId\" BETWEEN 1 AND {WorkOrderPriority.Max}");
					t.HasCheckConstraint("CK_fleet_service_schedule_category", $"\"CategoryId\" BETWEEN 1 AND {WorkOrderCategory.Max}");
					t.HasCheckConstraint("CK_fleet_service_schedule_interval", "\"TimeValue\" IS NOT NULL OR \"DistanceIntervalMeters\" IS NOT NULL OR \"EngineIntervalSeconds\" IS NOT NULL");
					t.HasCheckConstraint("CK_fleet_service_schedule_time", $"(\"TimeValue\" IS NULL AND \"TimeUnitId\" IS NULL) OR (\"TimeValue\" > 0 AND \"TimeUnitId\" IS NOT NULL AND \"TimeUnitId\" BETWEEN 1 AND {ServiceTimeUnit.Max} AND \"LastServiceDate\" IS NOT NULL)");
					t.HasCheckConstraint("CK_fleet_service_schedule_distance", "\"DistanceIntervalMeters\" IS NULL OR (\"DistanceIntervalMeters\" > 0 AND \"LastServiceMeters\" IS NOT NULL)");
					t.HasCheckConstraint("CK_fleet_service_schedule_engine", "\"EngineIntervalSeconds\" IS NULL OR (\"EngineIntervalSeconds\" > 0 AND \"LastServiceEngineSeconds\" IS NOT NULL)");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Task).HasMaxLength(ServiceScheduleLimits.Task);
				entity.Property(e => e.EstimatedHours).HasPrecision(8, 2);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.CompanyAssetId });
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne(e => e.CompanyAsset).WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetServiceScheduleCounter>(entity =>
			{
				entity.ToTable("fleet_service_schedule_counter");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetWorkOrderService>(entity =>
			{
				entity.ToTable("fleet_work_order_service");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => new { e.WorkOrderId, e.ScheduleId }).IsUnique();
				entity.HasIndex(e => e.ScheduleId, "UX_fleet_work_order_service_open").IsUnique().HasFilter("\"IsOpen\"");
				entity.HasOne<FleetWorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<FleetServiceSchedule>().WithMany().HasForeignKey(e => e.ScheduleId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetIncident>(entity =>
			{
				entity.ToTable("fleet_incident", t =>
				{
					t.HasCheckConstraint("CK_fleet_incident_type", $"\"TypeId\" BETWEEN 1 AND {IncidentType.Max}");
					t.HasCheckConstraint("CK_fleet_incident_severity", $"\"SeverityId\" BETWEEN 1 AND {IncidentSeverity.Max}");
					t.HasCheckConstraint("CK_fleet_incident_status", $"\"StatusId\" BETWEEN 1 AND {IncidentStatus.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Code).HasMaxLength(IncidentLimits.Code);
				entity.Property(e => e.Summary).HasMaxLength(IncidentLimits.Summary);
				entity.Property(e => e.Location).HasMaxLength(IncidentLimits.Location);
				entity.Property(e => e.Description).HasMaxLength(IncidentLimits.Description);
				entity.Property(e => e.ReportedBy).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.Witnesses).HasMaxLength(IncidentLimits.Witnesses);
				entity.Property(e => e.ThirdPartyName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.ThirdPartyPhone).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.ThirdPartyInsurance).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.InjuryDetails).HasMaxLength(IncidentLimits.InjuryDetails);
				entity.Property(e => e.AuthorityReportNumber).HasMaxLength(IncidentLimits.Text);
				entity.HasIndex(e => new { e.CompanyId, e.Code }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.IncidentDate });
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne(e => e.CompanyAsset).WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DriverUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetIncidentCounter>(entity =>
			{
				entity.ToTable("fleet_incident_counter");
				entity.HasKey(e => new { e.CompanyId, e.Year });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.Property(e => e.Year).ValueGeneratedNever();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetIncidentChange>(entity =>
			{
				entity.ToTable("fleet_incident_change", t => t.HasCheckConstraint("CK_fleet_incident_change_kind", $"\"KindId\" BETWEEN 1 AND {IncidentChangeKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.IncidentId);
				entity.HasOne<FleetIncident>().WithMany().HasForeignKey(e => e.IncidentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetIncidentFile>(entity =>
			{
				entity.ToTable("fleet_incident_file", t => t.HasCheckConstraint("CK_fleet_incident_file_kind", $"\"KindId\" BETWEEN 1 AND {IncidentFileKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(IncidentLimits.FileName);
				entity.Property(e => e.OriginalName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.ContentType).HasMaxLength(IncidentLimits.ContentType);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasIndex(e => e.IncidentId);
				entity.HasOne<FleetIncident>().WithMany().HasForeignKey(e => e.IncidentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetIncidentDepartment>(entity =>
			{
				entity.ToTable("fleet_incident_department", t => t.HasCheckConstraint("CK_fleet_incident_department_id", $"\"DepartmentId\" BETWEEN 1 AND {IncidentDepartment.Max}"));
				entity.HasKey(e => new { e.CompanyId, e.DepartmentId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.Property(e => e.DepartmentId).ValueGeneratedNever();
				entity.Property(e => e.ContactName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.Email).HasMaxLength(IncidentLimits.Text);
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetIncidentShare>(entity =>
			{
				entity.ToTable("fleet_incident_share", t =>
				{
					t.HasCheckConstraint("CK_fleet_incident_share_department", $"\"DepartmentId\" BETWEEN 1 AND {IncidentDepartment.Max}");
					t.HasCheckConstraint("CK_fleet_incident_share_status", $"\"StatusId\" BETWEEN 1 AND {IncidentShareStatus.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.ContactName).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.Email).HasMaxLength(IncidentLimits.Text);
				entity.Property(e => e.Note).HasMaxLength(IncidentLimits.Note);
				entity.Property(e => e.Problem).HasMaxLength(IncidentLimits.Problem);
				entity.HasIndex(e => e.EmailRef).IsUnique();
				entity.HasIndex(e => e.IncidentId);
				entity.HasIndex(e => e.IncidentId, "IX_fleet_incident_share_unfinished").HasFilter($"\"StatusId\" IN ({IncidentShareStatus.Sending}, {IncidentShareStatus.Accepted})");
				entity.HasOne<FleetIncident>().WithMany().HasForeignKey(e => e.IncidentId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.SharedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetExpense>(entity =>
			{
				entity.ToTable("fleet_expense", t =>
				{
					t.HasCheckConstraint("CK_fleet_expense_category", $"\"CategoryId\" BETWEEN 1 AND {ExpenseCategory.Max}");
					t.HasCheckConstraint("CK_fleet_expense_kind", $"\"KindId\" BETWEEN 1 AND {ExpenseKind.Max}");
					t.HasCheckConstraint("CK_fleet_expense_status", $"\"StatusId\" BETWEEN 1 AND {ExpenseStatus.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Item).HasMaxLength(ExpenseLimits.Text);
				entity.Property(e => e.Vendor).HasMaxLength(ExpenseLimits.Text);
				entity.Property(e => e.Job).HasMaxLength(ExpenseLimits.Text);
				entity.Property(e => e.Amount).HasPrecision(12, 2);
				entity.Property(e => e.Tip).HasPrecision(12, 2);
				entity.Property(e => e.Tax).HasPrecision(12, 2);
				entity.Property(e => e.Total).HasPrecision(12, 2);
				entity.Property(e => e.Miles).HasPrecision(9, 2);
				entity.Property(e => e.MileageRate).HasPrecision(6, 3);
				entity.Property(e => e.Notes).HasMaxLength(ExpenseLimits.Notes);
				entity.Property(e => e.Reason).HasMaxLength(ExpenseLimits.Reason);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.ExpenseDate });
				entity.HasIndex(e => e.CompanyId, "IX_fleet_expense_awaiting").HasFilter($"\"StatusId\" = {ExpenseStatus.Awaiting}");
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetExpenseCounter>(entity =>
			{
				entity.ToTable("fleet_expense_counter");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetExpenseAsset>(entity =>
			{
				entity.ToTable("fleet_expense_asset");
				entity.HasKey(e => new { e.ExpenseId, e.CompanyAssetId });
				entity.Property(e => e.Share).HasPrecision(12, 2);
				entity.HasIndex(e => e.CompanyAssetId);
				entity.HasOne<FleetExpense>().WithMany().HasForeignKey(e => e.ExpenseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne(e => e.CompanyAsset).WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetExpenseChange>(entity =>
			{
				entity.ToTable("fleet_expense_change", t => t.HasCheckConstraint("CK_fleet_expense_change_kind", $"\"KindId\" BETWEEN 1 AND {ExpenseChangeKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FromTotal).HasPrecision(12, 2);
				entity.Property(e => e.ToTotal).HasPrecision(12, 2);
				entity.Property(e => e.Reason).HasMaxLength(ExpenseLimits.Reason);
				entity.HasIndex(e => e.ExpenseId);
				entity.HasOne<FleetExpense>().WithMany().HasForeignKey(e => e.ExpenseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetExpenseFile>(entity =>
			{
				entity.ToTable("fleet_expense_file", t => t.HasCheckConstraint("CK_fleet_expense_file_kind", $"\"KindId\" IN ({IncidentFileKind.Photo}, {IncidentFileKind.Pdf})"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.FileName).HasMaxLength(ExpenseLimits.FileName);
				entity.Property(e => e.OriginalName).HasMaxLength(ExpenseLimits.Text);
				entity.Property(e => e.ContentType).HasMaxLength(ExpenseLimits.ContentType);
				entity.HasIndex(e => e.FileName).IsUnique();
				entity.HasIndex(e => e.ExpenseId);
				entity.HasOne<FleetExpense>().WithMany().HasForeignKey(e => e.ExpenseId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetFuelTransaction>(entity =>
			{
				entity.ToTable("fleet_fuel_transaction", t =>
				{
					t.HasCheckConstraint("CK_fleet_fuel_transaction_card", "\"CardLast4\" ~ '^[0-9]{4}$'");
					t.HasCheckConstraint("CK_fleet_fuel_transaction_disposition", $"\"DispositionId\" BETWEEN 1 AND {FuelDisposition.Max}");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.DriverName).HasMaxLength(FuelTransactionLimits.Text);
				// The check's pattern needs a deterministic collation.
				entity.Property(e => e.CardLast4).HasMaxLength(4).UseCollation("C");
				entity.Property(e => e.AssetText).HasMaxLength(CompanyAssetLimits.AssetCode);
				entity.Property(e => e.Station).HasMaxLength(FuelTransactionLimits.Text);
				entity.Property(e => e.FuelLitres).HasPrecision(10, 3);
				entity.Property(e => e.PricePerLitre).HasPrecision(12, 6);
				entity.Property(e => e.FuelAmount).HasPrecision(12, 2);
				entity.Property(e => e.DefLitres).HasPrecision(10, 3);
				entity.Property(e => e.DefAmount).HasPrecision(12, 2);
				entity.Property(e => e.NonFuelAmount).HasPrecision(12, 2);
				entity.Property(e => e.StartPercent).HasPrecision(5, 2);
				entity.Property(e => e.EndPercent).HasPrecision(5, 2);
				entity.Property(e => e.ProviderNumber).HasMaxLength(FuelTransactionLimits.ProviderNumber);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.ProviderNumber }).IsUnique().HasFilter("\"ProviderNumber\" IS NOT NULL");
				entity.HasIndex(e => new { e.CompanyId, e.PurchaseDate });
				entity.HasIndex(e => new { e.CompanyAssetId, e.PurchaseDate });
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne(e => e.CompanyAsset).WithMany().HasForeignKey(e => e.CompanyAssetId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ImportedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetFuelTransactionCounter>(entity =>
			{
				entity.ToTable("fleet_fuel_transaction_counter");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<FleetFuelTransactionChange>(entity =>
			{
				entity.ToTable("fleet_fuel_transaction_change", t => t.HasCheckConstraint("CK_fleet_fuel_transaction_change_kind", $"\"KindId\" BETWEEN 1 AND {FuelChangeKind.Max}"));
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.HasIndex(e => e.TransactionId);
				entity.HasOne<FleetFuelTransaction>().WithMany().HasForeignKey(e => e.TransactionId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
