using api_server.AuditLogs;
using api_server.CompanySettings;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	/// <summary>"Schedule Technician" of the order window. It only suggests: nothing is saved and nothing is refused.</summary>
	public interface ITechnicianScheduleService
	{
		Task<ScheduleDto> GetAsync(int companyId, int callerId, short? categoryId, int? orderId, CancellationToken cancellationToken);
	}

	public sealed class TechnicianScheduleService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : ITechnicianScheduleService
	{
		public async Task<ScheduleDto> GetAsync(int companyId, int callerId, short? categoryId, int? orderId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var people = await TechnicianReader.TechniciansAsync(repository, companyId, null, cancellationToken, q => access.People(reach, q, u => (int?)u.Id));
			if (people.Count == 0) return new ScheduleDto();
			var ids = people.Select(p => p.UserId).ToList();
			var profiles = (await repository.GetQueryable<FleetTechnicianProfile>(p => p.CompanyId == companyId && ids.Contains(p.UserId)).AsNoTracking().ToListAsync(cancellationToken))
				.ToDictionary(p => p.UserId);
			var qualified = people.Where(p => TechnicianSchedule.IsQualified(profiles.GetValueOrDefault(p.UserId)?.QualificationIds ?? [], categoryId)).ToList();

			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var now = TimeZoneInfo.ConvertTime(time.GetUtcNow(), AuditLogRules.ZoneOf(zoneId)).DateTime;
			var today = DateOnly.FromDateTime(now);
			var last = today.AddDays(TechnicianSchedule.Days - 1);
			var chosen = qualified.Select(p => p.UserId).ToList();
			// No first day: a long order scheduled earlier can still reach into these days.
			var busy = (await repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && o.StatusId != WorkOrderStatus.Completed && o.StatusId != WorkOrderStatus.Archived
						&& o.ScheduledDate != null && o.ScheduledDate <= last && o.AssigneeUserId != null && chosen.Contains(o.AssigneeUserId.Value) && o.Id != (orderId ?? 0))
					.AsNoTracking().Select(o => new { UserId = o.AssigneeUserId!.Value, o.ScheduledDate, o.ScheduledTime, o.EstimatedHours }).ToListAsync(cancellationToken))
				.ToLookup(o => o.UserId, o => new ScheduledOrder(o.ScheduledDate!.Value, o.ScheduledTime, o.EstimatedHours));

			return new ScheduleDto
			{
				AnyTechnician = true,
				Technicians = qualified.Select(p =>
				{
					var profile = profiles.GetValueOrDefault(p.UserId);
					var state = TechniciansService.StateOf(profile, today, instant => CompanyToday.DateOf(zoneId, instant));
					return new ScheduleTechnicianDto
					{
						UserId = p.UserId, Name = p.Name, DepotName = p.DepotName, RatingId = profile?.RatingId, Status = state.Code, StatusUntil = state.Until,
						Times = TechnicianSchedule.FreeTimes(state.Code, profile?.TimeOffFrom, profile?.TimeOffTo, busy[p.UserId].ToList(), now)
							.Select(t => new FreeTimeDto { Date = DateOnly.FromDateTime(t), Time = TimeOnly.FromDateTime(t) }).ToList(),
					};
				}).ToList(),
			};
		}
	}
}
