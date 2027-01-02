using api_server.BillingManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.AdminDashboard
{
	public interface IAdminDashboardService
	{
		Task<AdminUsersDto> UsersAsync(int companyId, CancellationToken cancellationToken);
		Task<AdminBillingDto> BillingAsync(int companyId, CancellationToken cancellationToken);
		Task<AdminOrganizationDto> OrganizationAsync(int companyId, int userId, CancellationToken cancellationToken);
	}

	/// <summary>Numbers only, counted in the database with the conditions of the pages they link to.</summary>
	public sealed class AdminDashboardService(IRepository repository, IPurchasesService purchases, IPurchaseInvoicesService invoices, IPurchaseAccountService account, TimeProvider time, api_server.OrgAccess.IOrgAccessService access) : IAdminDashboardService
	{
		private const int OldInvitationDays = 7;
		private const int Months = 12;

		public async Task<AdminUsersDto> UsersAsync(int companyId, CancellationToken cancellationToken)
		{
			var users = repository.GetQueryable<User2Company>(x => x.CompanyId == companyId && x.StatusId != User2CompanyStatus.Deleted && x.StatusId != User2CompanyStatus.DeletedBySiteAdmin).AsNoTracking();
			// Invitations to a person (the company's join code is not one).
			var invitations = repository.GetQueryable<UserJoinInvitation>(i => i.CompanyId == companyId && i.TypeId != UserJoinInvitationType.Company).AsNoTracking();
			var now = time.GetUtcNow().UtcDateTime;
			var old = now.AddDays(-OldInvitationDays);
			var pending = invitations.Where(i => i.StatusId == UserJoinInvitationStatus.Active && i.ExpirationDate > now);
			return new AdminUsersDto
			{
				Users = await users.CountAsync(cancellationToken),
				Active = await users.CountAsync(x => x.StatusId == User2CompanyStatus.Active, cancellationToken),
				InvitationsPending = await pending.CountAsync(cancellationToken),
				InvitationsExpired = await invitations.CountAsync(i => i.StatusId == UserJoinInvitationStatus.Expired || (i.StatusId == UserJoinInvitationStatus.Active && i.ExpirationDate <= now), cancellationToken),
				HasOldInvitations = await pending.AnyAsync(i => i.CreationDate < old, cancellationToken),
				AccessRequests = await repository.GetQueryable<UserJoinRequest>(r => r.CompanyId == companyId && r.StatusId == UserJoinRequestStatus.RequestedByUser).AsNoTracking().CountAsync(cancellationToken),
			};
		}

		public async Task<AdminBillingDto> BillingAsync(int companyId, CancellationToken cancellationToken)
		{
			var sellers = (await purchases.GetContextAsync(companyId, cancellationToken)).Sellers;
			if (sellers.Count == 0) return new AdminBillingDto();
			var balance = await invoices.OutstandingAsync(companyId, cancellationToken);
			var plans = await account.PlansAsync(companyId, cancellationToken);
			var months = await repository.GetQueryable<BillingDocument>(d => d.BuyerCompanyId == companyId).AsNoTracking().Where(PurchaseRules.InvoiceVisible)
				.Where(d => d.StatusId != BillingDocumentStatus.Void && d.BilledMonth != null)
				.GroupBy(d => d.BilledMonth).Select(g => new { Month = g.Key, Total = g.Sum(d => d.Total) })
				.OrderByDescending(g => g.Month).Take(Months).ToListAsync(cancellationToken);
			return new AdminBillingDto
			{
				HasSeller = true,
				OpenBalance = balance.BalanceDue,
				PastDueCount = balance.PastDueCount,
				PastDueAmount = balance.PastDueAmount,
				Sellers = sellers.Select(s =>
				{
					var found = plans.GetValueOrDefault(s.CompanyId);
					return new AdminSellerPlansDto { CompanyId = s.CompanyId, Name = s.Name, MonthlyTotal = found.MonthlyTotal, ActiveCount = found.ActiveCount };
				}).ToList(),
				NoBillingContact = (await BuyerContactReader.WithPersonAsync(repository, [companyId], cancellationToken)).Count == 0,
				Months = months.OrderBy(m => m.Month).Select(m => new AdminMonthDto { Month = m.Month!.Value, Total = m.Total }).ToList(),
			};
		}

		public async Task<AdminOrganizationDto> OrganizationAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var units = await access.OnUnits(reach, repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId && u.IsActive), u => (int?)u.Id).AsNoTracking()
				.GroupBy(u => u.OrgUnitLevelId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			short[] adminRoles = [OrgRole.SystemAdmin, OrgRole.DivisionAdmin, OrgRole.RegionAdmin, OrgRole.BranchAdmin];
			// The join of the assignment list: an assignment of a missing user is not listed there either.
			var admins = await (from a in access.OnUnits(reach, repository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId && adminRoles.Contains(a.OrgRoleId)), a => (int?)a.OrgUnitId).AsNoTracking()
				join u in repository.GetQueryable<User>().AsNoTracking() on a.UserId equals u.Id
				select a.Id).CountAsync(cancellationToken);
			return new AdminOrganizationDto
			{
				Corporate = units.GetValueOrDefault(OrgUnitLevel.Corporate),
				Divisions = units.GetValueOrDefault(OrgUnitLevel.Division),
				Regions = units.GetValueOrDefault(OrgUnitLevel.Region),
				Branches = units.GetValueOrDefault(OrgUnitLevel.Branch),
				Admins = admins,
			};
		}
	}
}
