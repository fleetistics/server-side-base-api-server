using api_server.CompanySettings;
using api_server.Jobs;
using db_model.Companies;
using db_model.Contacts;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Home
{
	public interface IHomeSectionsService
	{
		Task<HomeJobCountsDto> JobCountsAsync(int companyId, CancellationToken cancellationToken);
		Task<List<HomeJobDto>> JobsAsync(int companyId, CancellationToken cancellationToken);
		Task<HomeAppointmentCountsDto> AppointmentCountsAsync(int companyId, CancellationToken cancellationToken);
		Task<HomeActivityCountsDto> ActivityCountsAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<List<HomeActivityDto>> ActivitiesAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>The counts and first rows of the Home sections that no other page's endpoint gives.</summary>
	public sealed class HomeSectionsService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IHomeSectionsService
	{
		public const int Rows = 5;

		private IQueryable<Job> Jobs(int companyId) => repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking();

		public async Task<HomeJobCountsDto> JobCountsAsync(int companyId, CancellationToken cancellationToken)
		{
			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			var rows = JobAttention.Rows(repository, companyId, days.Today);
			return new HomeJobCountsDto
			{
				Late = await JobAttention.Of(rows, JobAttention.Late).CountAsync(cancellationToken),
				RequiresInvoicing = await JobAttention.Of(rows, JobAttention.Invoice).CountAsync(cancellationToken),
				Unscheduled = await JobAttention.Of(rows, JobAttention.Unscheduled).CountAsync(cancellationToken),
				ActionRequired = await JobAttention.Of(rows, JobAttention.Action).CountAsync(cancellationToken),
				Attention = await JobAttention.Any(rows).CountAsync(cancellationToken),
				Open = await rows.CountAsync(cancellationToken),
				All = await Jobs(companyId).CountAsync(cancellationToken),
			};
		}

		public async Task<List<HomeJobDto>> JobsAsync(int companyId, CancellationToken cancellationToken)
		{
			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			var found = await JobAttention.Ordered(JobAttention.Rows(repository, companyId, days.Today)).Take(Rows).ToListAsync(cancellationToken);
			var names = await JobContacts.NamesAsync(repository, found.Where(r => r.Job.AssigneeUserId != null).Select(r => r.Job.AssigneeUserId!.Value), cancellationToken);
			return found.Select(r => new HomeJobDto
			{
				Id = r.Job.Id, Number = r.Job.Number, Title = r.Job.Title, Customer = r.Job.CompanyName ?? r.Job.ContactName,
				AssigneeName = r.Job.AssigneeUserId is { } u ? names.GetValueOrDefault(u) : null, Total = r.Job.Total, StepId = r.Job.StepId, PlannedDate = r.Job.PlannedDate,
				NeedsAttention = r.Late || r.RequiresInvoicing || r.Unscheduled || r.ActionRequired,
			}).ToList();
		}

		public async Task<HomeAppointmentCountsDto> AppointmentCountsAsync(int companyId, CancellationToken cancellationToken)
		{
			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			return new HomeAppointmentCountsDto
			{
				Timed = await JobProgressReader.Planned(repository, companyId, days.Today, days.Today).CountAsync(j => j.PlannedTime != null, cancellationToken),
				All = await Jobs(companyId).CountAsync(cancellationToken),
			};
		}

		/// <summary>
		/// The activities the caller may see: the rule of the private <c>ActivitiesService.VisibleActivities</c> (Controllers/Contacts/Services), repeated
		/// exactly. A private activity of another person is in no row and no count.
		/// </summary>
		private IQueryable<Activity> Visible(int companyId, int userId) =>
			repository.GetQueryable<Activity>(a => a.OwnerCompanyId == companyId && (a.OwnerUserId == null || a.OwnerUserId == userId)).AsNoTracking();

		private IQueryable<Activity> Scheduled(int companyId, int userId) => Visible(companyId, userId).Where(a => a.StatusId == ActivityStatus.Scheduled);

		public async Task<HomeActivityCountsDto> ActivityCountsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			var now = days.Now;
			var tomorrow = days.StartOf(days.Today.AddDays(1));
			var scheduled = Scheduled(companyId, userId);
			return new HomeActivityCountsDto
			{
				Overdue = await scheduled.CountAsync(a => a.StartAt < now, cancellationToken),
				Today = await scheduled.CountAsync(a => a.StartAt >= now && a.StartAt < tomorrow, cancellationToken),
				Later = await scheduled.CountAsync(a => a.StartAt >= tomorrow && a.StartAt >= now, cancellationToken),
				All = await Visible(companyId, userId).CountAsync(cancellationToken),
			};
		}

		public async Task<List<HomeActivityDto>> ActivitiesAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var now = time.GetUtcNow().UtcDateTime;
			var found = await Scheduled(companyId, userId).OrderBy(a => a.StartAt).ThenBy(a => a.Id).Take(Rows).ToListAsync(cancellationToken);
			var companyIds = found.Where(a => a.CompanyId != null).Select(a => a.CompanyId!.Value).Distinct().ToList();
			var companies = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name })
				.ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			var names = await JobContacts.NamesAsync(repository, found.SelectMany(a => new[] { a.ContactUserId, a.AssignedToUserId }).Where(i => i != null).Select(i => i!.Value), cancellationToken);
			return found.Select(a => new HomeActivityDto
			{
				Id = a.Id, TypeId = a.TypeId, Subject = a.Subject, StartAt = a.StartAt, IsOverdue = a.StartAt < now,
				CompanyName = a.CompanyId is { } company ? companies.GetValueOrDefault(company) : null,
				ContactName = a.ContactUserId is { } contact ? names.GetValueOrDefault(contact) : null,
				AssignedToName = a.AssignedToUserId is { } assigned ? names.GetValueOrDefault(assigned) : null,
			}).ToList();
		}
	}
}
