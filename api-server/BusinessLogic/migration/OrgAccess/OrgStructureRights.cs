using api_server.AiCore;
using db_model.Companies;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.OrgAccess
{
	/// <summary>
	/// Who may change the organization: units, assignments, the draft and the switch. Active members with the org role System Admin at Corporate; when the company has no
	/// such active person, active members with the system role Administrator. Writers ask under the company's org lock.
	/// </summary>
	public interface IOrgStructureRights
	{
		Task<bool> CanChangeAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	public sealed class OrgStructureRights(IRepository repository, IAiAccessService access) : IOrgStructureRights
	{
		public async Task<bool> CanChangeAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var admins = await (
				from a in repository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && a.OrgRoleId == OrgRole.SystemAdmin).AsNoTracking()
				join u in repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId && u.OrgUnitLevelId == OrgUnitLevel.Corporate).AsNoTracking() on a.OrgUnitId equals u.Id
				join m in repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking() on a.UserId equals m.UserId
				join p in repository.GetQueryable<User>(p => p.StatusId == UserStatus.Active).AsNoTracking() on a.UserId equals p.Id
				select a.UserId).Distinct().ToListAsync(cancellationToken);
			return admins.Count > 0 ? admins.Contains(userId) : await access.IsAdministratorAsync(userId, companyId, cancellationToken);
		}
	}
}
