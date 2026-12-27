using db_model.Companies;
using db_model.TimeOff;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext
	{
		private void createTimeOffModel(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<TimeOffRequest>(entity =>
			{
				entity.ToTable("time_off_request", t =>
				{
					t.HasCheckConstraint("CK_time_off_request_type", $"\"TypeId\" BETWEEN 1 AND {TimeOffType.Max}");
					t.HasCheckConstraint("CK_time_off_request_status", $"\"StatusId\" BETWEEN 1 AND {TimeOffStatus.Max}");
					t.HasCheckConstraint("CK_time_off_request_dates", "\"EndDate\" >= \"StartDate\"");
				});
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.OtherType).HasMaxLength(TimeOffLimits.OtherType);
				entity.Property(e => e.Reason).HasMaxLength(TimeOffLimits.Reason);
				entity.Property(e => e.Note).HasMaxLength(TimeOffLimits.Note);
				entity.HasIndex(e => new { e.CompanyId, e.Number }).IsUnique();
				entity.HasIndex(e => new { e.CompanyId, e.UserId, e.StartDate });
				entity.HasIndex(e => new { e.CompanyId, e.StatusId });
				entity.HasOne(e => e.Company).WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<TimeOffRequestCounter>(entity =>
			{
				entity.ToTable("time_off_request_counter");
				entity.HasKey(e => new { e.CompanyId });
				entity.Property(e => e.CompanyId).ValueGeneratedNever();
				entity.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
			});

			modelBuilder.Entity<TimeOffRequestChange>(entity =>
			{
				entity.ToTable("time_off_request_change");
				entity.HasKey(e => new { e.Id });
				entity.Property(e => e.Id).ValueGeneratedOnAdd();
				entity.Property(e => e.Note).HasMaxLength(TimeOffLimits.Note);
				entity.HasIndex(e => e.RequestId);
				entity.HasOne<TimeOffRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Restrict);
				entity.HasOne<User>().WithMany().HasForeignKey(e => e.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
			});
		}
	}
}
