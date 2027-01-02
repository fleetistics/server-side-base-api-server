using api_server.CompanySettings;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.FleetManagement
{
	public enum TechnicianOutcome { Done, NotFound, Changed, Invalid }

	public sealed record TechnicianResult(TechnicianOutcome Outcome, TechnicianDto? Value = null, IDictionary<string, string[]>? Errors = null);

	/// <summary>The roster of Fleet ▸ Technicians and one person's profile.</summary>
	public interface ITechniciansService
	{
		Task<TechnicianListDto> ListAsync(int companyId, int callerId, CancellationToken cancellationToken);
		Task<TechnicianDto?> GetAsync(int companyId, int callerId, int userId, CancellationToken cancellationToken);
		Task<TechnicianResult> SaveAsync(int companyId, int callerId, int userId, TechnicianSaveDto request, CancellationToken cancellationToken);
	}

	public sealed class TechniciansService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : ITechniciansService
	{
		public async Task<TechnicianListDto> ListAsync(int companyId, int callerId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var people = await TechnicianReader.TechniciansAsync(repository, companyId, null, cancellationToken, q => access.People(reach, q, u => (int?)u.Id));
			if (people.Count == 0) return new TechnicianListDto();
			var ids = people.Select(p => p.UserId).ToList();
			var profiles = (await repository.GetQueryable<FleetTechnicianProfile>(p => p.CompanyId == companyId && ids.Contains(p.UserId)).AsNoTracking().ToListAsync(cancellationToken))
				.ToDictionary(p => p.UserId);
			var open = (await WorkOrderReach.Seen(access, reach, repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && o.StatusId != WorkOrderStatus.Completed && o.StatusId != WorkOrderStatus.Archived && o.AssigneeUserId != null))
					.GroupBy(o => o.AssigneeUserId!.Value).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken))
				.ToDictionary(g => g.UserId, g => g.Count);
			var done = (await TechnicianReader.CompletedAsync(repository, companyId, TechnicianReader.Ever, TechnicianReader.Never, cancellationToken, q => WorkOrderReach.Seen(access, reach, q)))
				.Where(o => o.CreditUserId != null).GroupBy(o => o.CreditUserId!.Value).ToDictionary(g => g.Key, g => g.Count());
			var (today, dayOf) = await CalendarAsync(companyId, cancellationToken);

			return new TechnicianListDto
			{
				Items = people.Select(person =>
				{
					var profile = profiles.GetValueOrDefault(person.UserId);
					var state = StateOf(profile, today, dayOf);
					return new TechnicianRowDto
					{
						UserId = person.UserId, Name = person.Name, DepotId = person.DepotId, DepotName = person.DepotName,
						EmployeeNumber = profile?.EmployeeNumber, JobTitle = profile?.JobTitle, RatingId = profile?.RatingId, QualificationIds = profile?.QualificationIds ?? [],
						Status = state.Code, StatusSince = state.Since, StatusUntil = state.Until,
						Open = open.GetValueOrDefault(person.UserId), Done = done.GetValueOrDefault(person.UserId),
					};
				}).ToList(),
			};
		}

		public async Task<TechnicianDto?> GetAsync(int companyId, int callerId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			var person = (await TechnicianReader.TechniciansAsync(repository, companyId, userId, cancellationToken, q => access.People(reach, q, u => (int?)u.Id))).SingleOrDefault();
			if (person == null) return null;
			var profile = await repository.GetQueryable<FleetTechnicianProfile>(p => p.CompanyId == companyId && p.UserId == userId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var (today, dayOf) = await CalendarAsync(companyId, cancellationToken);
			var state = StateOf(profile, today, dayOf);
			return new TechnicianDto
			{
				UserId = person.UserId, Name = person.Name, Email = person.Email, Phone = person.Phone, DepotId = person.DepotId, DepotName = person.DepotName,
				Version = profile == null ? null : WorkOrderRules.Version(profile.LatestUpdate),
				EmployeeNumber = profile?.EmployeeNumber, JobTitle = profile?.JobTitle, RatingId = profile?.RatingId, QualificationIds = profile?.QualificationIds ?? [],
				Certifications = profile?.Certifications, Manager = profile?.Manager, HourlyRate = profile?.HourlyRate,
				Status = state.Code, StatusSince = state.Since, StatusUntil = state.Until, TimeOffFrom = profile?.TimeOffFrom, TimeOffTo = profile?.TimeOffTo,
			};
		}

		public async Task<TechnicianResult> SaveAsync(int companyId, int callerId, int userId, TechnicianSaveDto request, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, callerId, cancellationToken);
			if ((await TechnicianReader.TechniciansAsync(repository, companyId, userId, cancellationToken, q => access.People(reach, q, u => (int?)u.Id))).Count == 0) return new(TechnicianOutcome.NotFound);
			var (today, dayOf) = await CalendarAsync(companyId, cancellationToken);
			var errors = Validate(request, today);
			if (errors.Count > 0) return new(TechnicianOutcome.Invalid, Errors: errors);

			var profile = await repository.GetQueryable<FleetTechnicianProfile>(p => p.CompanyId == companyId && p.UserId == userId).SingleOrDefaultAsync(cancellationToken);
			var version = WorkOrderRules.Text(request.Version);
			if ((profile == null) != (version == null) || (profile != null && WorkOrderRules.Version(profile.LatestUpdate) != version)) return new(TechnicianOutcome.Changed);

			var shown = StateOf(profile, today, dayOf).Code;
			if (profile == null)
			{
				profile = new FleetTechnicianProfile { CompanyId = companyId, UserId = userId };
				repository.Create(profile);
			}
			profile.EmployeeNumber = WorkOrderRules.Text(request.EmployeeNumber);
			profile.JobTitle = WorkOrderRules.Text(request.JobTitle);
			profile.RatingId = request.RatingId;
			profile.QualificationIds = (request.QualificationIds ?? []).Distinct().Order().ToArray();
			profile.Certifications = WorkOrderRules.Text(request.Certifications);
			profile.Manager = WorkOrderRules.Text(request.Manager);
			profile.HourlyRate = request.HourlyRate;
			profile.TimeOffFrom = request.TimeOffFrom;
			profile.TimeOffTo = request.TimeOffTo;

			short? clock = request.Status switch { TechnicianState.ClockedIn => TechnicianClockStatus.In, TechnicianState.ClockedOut => TechnicianClockStatus.Out, _ => null };
			// The date moves when the status differs from the stored one or from the one shown (a status from before a time off is shown as not recorded).
			if (clock != profile.ClockStatusId || (clock != null && shown != request.Status))
			{
				profile.ClockStatusId = clock;
				profile.ClockStatusDate = clock == null ? null : time.GetUtcNow().UtcDateTime;
			}

			try
			{
				await repository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				return new(TechnicianOutcome.Changed);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				return new(TechnicianOutcome.Changed);
			}
			return new(TechnicianOutcome.Done, await GetAsync(companyId, callerId, userId, cancellationToken));
		}

		private static Dictionary<string, string[]> Validate(TechnicianSaveDto request, DateOnly today)
		{
			var errors = new Dictionary<string, string[]>();
			void Length(string field, string? value, int max)
			{
				if (WorkOrderRules.Text(value)?.Length > max) errors[field] = [$"At most {max} characters."];
			}
			Length(nameof(request.EmployeeNumber), request.EmployeeNumber, TechnicianLimits.EmployeeNumber);
			Length(nameof(request.JobTitle), request.JobTitle, TechnicianLimits.JobTitle);
			Length(nameof(request.Certifications), request.Certifications, TechnicianLimits.Certifications);
			Length(nameof(request.Manager), request.Manager, TechnicianLimits.Manager);
			if (request.RatingId is < TechnicianRating.Beginner or > TechnicianRating.Advanced) errors[nameof(request.RatingId)] = ["Choose a rating."];
			if (request.QualificationIds?.Any(q => q < 1 || q > TechnicianQualification.Max) == true) errors[nameof(request.QualificationIds)] = ["Choose from the list."];
			if (request.HourlyRate is { } rate && (rate < 0 || rate > TechnicianLimits.MaxHourlyRate || decimal.Round(rate, 2) != rate))
				errors[nameof(request.HourlyRate)] = ["Enter an amount from 0, with at most two decimals."];

			if (request.Status is not (TechnicianState.ClockedIn or TechnicianState.ClockedOut or TechnicianState.OnPto or TechnicianState.NotRecorded))
				errors[nameof(request.Status)] = ["Choose a status."];
			var from = request.TimeOffFrom;
			var to = request.TimeOffTo;
			static bool YearOk(DateOnly? day) => day is not { } d || d.Year is >= TechnicianLimits.MinYear and <= TechnicianLimits.MaxYear;
			if (!YearOk(from)) errors[nameof(request.TimeOffFrom)] = ["Enter a valid date."];
			else if (!YearOk(to)) errors[nameof(request.TimeOffTo)] = ["Enter a valid date."];
			else if ((from == null) != (to == null)) errors[from == null ? nameof(request.TimeOffFrom) : nameof(request.TimeOffTo)] = ["Enter both dates, or neither."];
			else if (to < from) errors[nameof(request.TimeOffTo)] = ["The last day is before the first."];
			else
			{
				var now = from <= today && to >= today;
				if (request.Status == TechnicianState.OnPto && !now) errors[nameof(request.TimeOffFrom)] = ["On PTO needs dates that include today."];
				if (request.Status is TechnicianState.ClockedIn or TechnicianState.ClockedOut && now)
					errors[nameof(request.TimeOffFrom)] = ["The time off includes today. Choose On PTO, or change the dates."];
			}
			return errors;
		}

		internal static TechnicianState StateOf(FleetTechnicianProfile? profile, DateOnly today, Func<DateTime, DateOnly> dayOf) =>
			TechnicianStatus.Read(profile?.ClockStatusId, profile?.ClockStatusDate, profile?.TimeOffFrom, profile?.TimeOffTo, today, dayOf);

		private async Task<(DateOnly Today, Func<DateTime, DateOnly> DayOf)> CalendarAsync(int companyId, CancellationToken cancellationToken)
		{
			var zone = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			return (CompanyToday.In(zone, time.GetUtcNow(), out _), instant => CompanyToday.DateOf(zone, instant));
		}
	}
}
