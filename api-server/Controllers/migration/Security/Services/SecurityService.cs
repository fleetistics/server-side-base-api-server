using api_server.Mfa;
using db_model.Companies;
using db_model.Mfa;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.Security
{
	public interface ISecurityService
	{
		Task<SecurityOverviewDto> OverviewAsync(int companyId, CancellationToken cancellationToken);
		Task<SecurityPeoplePageDto> WithoutTwoFactorAsync(int companyId, string? search, int page, CancellationToken cancellationToken);
	}

	/// <summary>
	/// How well the sign-in of a company is protected, read only. Two-factor and wrong codes belong to a person, not to a company: someone in two
	/// companies counts in both.
	/// </summary>
	public sealed class SecurityService(IRepository repository, IOptions<MfaOptions> mfa, TimeProvider time) : ISecurityService
	{
		private const int PageSize = 20;

		// Active members of the company whose user is Active, as KioskPeople.Members.
		private IQueryable<User> Members(int companyId)
		{
			var memberships = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking();
			return repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking().Where(u => memberships.Any(m => m.UserId == u.Id));
		}

		public async Task<SecurityOverviewDto> OverviewAsync(int companyId, CancellationToken cancellationToken)
		{
			var now = time.GetUtcNow().UtcDateTime;
			var since = now.AddHours(-24);
			var members = Members(companyId);
			return new SecurityOverviewDto
			{
				People = await members.CountAsync(cancellationToken),
				WithTwoFactor = await members.CountAsync(u => u.IsMfaEnabled == true, cancellationToken),
				TwoFactorEnabled = mfa.Value.Enabled,
				// A session that simply ran out can still have the status Active.
				ActiveSessions = await repository.GetQueryable<UserSession>(s => s.CompanyId == companyId && s.StatusId == UserSessionStatus.Active
					&& s.Token.ExpirationTime > now).AsNoTracking().CountAsync(cancellationToken),
				// An MFA event has no company: the members are the only separation.
				WrongCodes24h = await repository.GetQueryable<MfaEvent>(e => e.TypeId == MfaEventType.CodeFailed && e.CreationDate >= since).AsNoTracking()
					.Where(e => members.Any(u => u.Id == e.UserId)).CountAsync(cancellationToken),
			};
		}

		public async Task<SecurityPeoplePageDto> WithoutTwoFactorAsync(int companyId, string? search, int page, CancellationToken cancellationToken)
		{
			var without = Members(companyId).Where(u => u.IsMfaEnabled != true);
			var all = await without.CountAsync(cancellationToken);
			var total = all;
			if (!string.IsNullOrWhiteSpace(search))
			{
				var term = search.Trim().ToLower();
				without = without.Where(u => EF.Functions.Collate(u.DisplayName, "default").ToLower().Contains(term));
				total = await without.CountAsync(cancellationToken);
			}
			var people = await without.OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Skip((page - 1) * PageSize).Take(PageSize)
				.Select(u => new SecurityPersonDto { Id = u.Id, Name = u.DisplayName }).ToListAsync(cancellationToken);
			return new SecurityPeoplePageDto { People = people, Total = total, All = all };
		}
	}
}
