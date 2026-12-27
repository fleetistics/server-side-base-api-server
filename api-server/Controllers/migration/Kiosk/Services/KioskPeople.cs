using db_model.Companies;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Kiosk
{
	/// <summary>Who can use the time clock, and the department of a person: the main organization unit.</summary>
	internal static class KioskPeople
	{
		/// <summary>Active members of the company whose user is Active, by the rule of role assignments.</summary>
		public static IQueryable<User> Members(IRepository repository, int companyId)
		{
			var memberships = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking();
			return repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking().Where(u => memberships.Any(m => m.UserId == u.Id));
		}

		public static async Task<Dictionary<int, string>> DepartmentsAsync(IRepository repository, int companyId, IReadOnlyCollection<int> userIds,
			CancellationToken cancellationToken)
		{
			var rows = await (from a in repository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.IsMain && userIds.Contains(a.UserId)).AsNoTracking()
				join u in repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on a.OrgUnitId equals u.Id
				select new { a.UserId, u.Name }).ToListAsync(cancellationToken);
			return rows.ToDictionary(r => r.UserId, r => r.Name);
		}
	}
}
