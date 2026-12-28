using db_model.Rideshare;
using db_model.ScheduledReports;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	/// <summary>The planning of the reminder emails; the caller saves in the reservation's transaction.</summary>
	internal static class RideshareNotices
	{
		/// <summary>The design's schedule, all on.</summary>
		private static readonly RideshareReminderDto[] Defaults =
		[
			new() { Id = RideshareReminder.Made, IsOn = true, Amount = 0, UnitId = RideshareUnit.Hours },
			new() { Id = RideshareReminder.Pickup, IsOn = true, Amount = 1, UnitId = RideshareUnit.Days },
			new() { Id = RideshareReminder.KeyPickup, IsOn = true, Amount = 2, UnitId = RideshareUnit.Hours },
			new() { Id = RideshareReminder.DropOff, IsOn = true, Amount = 2, UnitId = RideshareUnit.Hours },
			new() { Id = RideshareReminder.KeyDropOff, IsOn = true, Amount = 1, UnitId = RideshareUnit.Hours },
			new() { Id = RideshareReminder.Fuel, IsOn = true, Amount = 3, UnitId = RideshareUnit.Hours },
		];

		public static async Task<List<RideshareReminderDto>> ScheduleAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var rows = await repository.GetQueryable<RideshareReminderSetting>(s => s.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken);
			return Defaults.Select(d => rows.SingleOrDefault(r => r.ReminderId == d.Id) is { } row
				? new RideshareReminderDto { Id = d.Id, IsOn = row.IsOn, Amount = row.Amount, UnitId = row.UnitId } : d).ToList();
		}

		private static DateTime Due(RideshareReminderDto reminder, RideshareReservation r, DateTime now)
		{
			if (reminder.Id == RideshareReminder.Made) return now;
			var anchor = reminder.Id is RideshareReminder.Pickup or RideshareReminder.KeyPickup ? r.StartDate : r.EndDate;
			return anchor.AddHours(-reminder.Amount * (reminder.UnitId == RideshareUnit.Days ? 24 : 1));
		}

		/// <summary>
		/// Brings the waiting emails of a saved reservation in line with its times, its driver and the schedule as it is now. A reminder that was sent for
		/// a time that still holds is not planned again. <paramref name="newDriver"/> is true for a new reservation too: only then "made" is planned.
		/// </summary>
		public static async Task PlanAsync(IRepository repository, RideshareReservation r, bool newDriver, DateTime now, CancellationToken cancellationToken)
		{
			var rows = await repository.GetQueryable<RideshareNotice>(n => n.ReservationId == r.Id).AsTracking().ToListAsync(cancellationToken);
			foreach (var row in rows.Where(n => n.EmailStatusId == ReportEmailStatus.Waiting && n.DriverUserId != r.DriverUserId)) Drop(repository, row);

			foreach (var reminder in await ScheduleAsync(repository, r.CompanyId, cancellationToken))
			{
				if (reminder.Id == RideshareReminder.Made && !newDriver) continue;
				DateTime? due = reminder.IsOn ? Due(reminder, r, now) : null;
				var own = rows.Where(n => n.ReminderId == reminder.Id && n.DriverUserId == r.DriverUserId).ToList();
				foreach (var row in own.Where(n => n.EmailStatusId == ReportEmailStatus.Waiting && n.DueDate != due)) Drop(repository, row);
				if (due == null) continue;
				var same = own.SingleOrDefault(n => n.DueDate == due);
				if (same != null)
				{
					// Planned before and withdrawn without ever going out.
					if (same.EmailStatusId == ReportEmailStatus.Canceled && same.Attempts == 0 && due >= now) (same.EmailStatusId, same.Problem) = (ReportEmailStatus.Waiting, null);
				}
				else if (due >= now)
				{
					repository.Create(new RideshareNotice
					{
						ReservationId = r.Id, CompanyId = r.CompanyId, ReminderId = reminder.Id, DriverUserId = r.DriverUserId, DueDate = due.Value,
						EmailStatusId = ReportEmailStatus.Waiting,
					});
				}
			}
		}

		/// <summary>Withdraws the waiting emails of the given reminders, or of all of them.</summary>
		public static async Task CancelAsync(IRepository repository, int reservationId, string reason, CancellationToken cancellationToken, params short[] reminders)
		{
			var rows = await repository.GetQueryable<RideshareNotice>(n => n.ReservationId == reservationId && n.EmailStatusId == ReportEmailStatus.Waiting)
				.AsTracking().ToListAsync(cancellationToken);
			foreach (var row in rows.Where(n => reminders.Length == 0 || reminders.Contains(n.ReminderId)))
			{
				row.EmailStatusId = ReportEmailStatus.Canceled;
				row.NextAttempt = null;
				row.Problem = reason;
			}
		}

		/// <summary>A replaced email that never went out is removed; one that was tried stays as not sent.</summary>
		private static void Drop(IRepository repository, RideshareNotice row)
		{
			if (row.Attempts == 0) repository.DbContext.Remove(row);
			else (row.EmailStatusId, row.NextAttempt, row.Problem) = (ReportEmailStatus.Canceled, null, "The reservation was changed.");
		}
	}
}
