using db_model.Contacts;
using db_model.SalesManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	/// <summary>The activities and opportunities the Sales figures count, and the company's calendar days as instants.</summary>
	public static class SalesQueries
	{
		/// <summary>
		/// The sales activities the user sees: about a company the user sees that is in the pipeline or has an opportunity. The activity rule is that of
		/// <c>ActivitiesService.VisibleActivities</c> (private there, so repeated): company-wide, or private to the user.
		/// </summary>
		public static IQueryable<Activity> Activities(IRepository repository, int companyId, int userId)
		{
			var links = SalesVisibility.Links(repository, companyId, userId);
			var entries = repository.GetQueryable<PipelineEntry>(e => e.OwnerCompanyId == companyId);
			var opportunities = repository.GetQueryable<Opportunity>(o => o.OwnerCompanyId == companyId);
			var closed = SalesAccess.IsClosed(companyId);
			return repository.GetQueryable<Activity>(a => !closed && a.OwnerCompanyId == companyId && (a.OwnerUserId == null || a.OwnerUserId == userId) && a.CompanyId != null
				&& links.Any(l => l.ContactCompanyId == a.CompanyId)
				&& (entries.Any(e => e.CompanyId == a.CompanyId) || opportunities.Any(o => o.CompanyId == a.CompanyId))).AsNoTracking();
		}

		public static IQueryable<Opportunity> Opportunities(IRepository repository, int companyId, int userId)
		{
			var links = SalesVisibility.Links(repository, companyId, userId);
			var closed = SalesAccess.IsClosed(companyId);
			return repository.GetQueryable<Opportunity>(o => !closed && o.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == o.CompanyId)).AsNoTracking();
		}

		/// <summary>The UTC instant at which the day starts in the time zone; UTC for an unknown id.</summary>
		public static DateTime StartOfDay(string? timeZoneId, DateOnly day)
		{
			var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
			if (!string.IsNullOrEmpty(timeZoneId))
			{
				try
				{
					var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
					// A zone that jumps over midnight starts the day an hour later.
					return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(local) ? local.AddHours(1) : local, zone);
				}
				catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { }
			}
			return DateTime.SpecifyKind(local, DateTimeKind.Utc);
		}
	}
}
