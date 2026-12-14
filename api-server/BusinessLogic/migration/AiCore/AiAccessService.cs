using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.AiCore
{
	public interface IAiAccessService
	{
		/// <summary>
		/// True when <paramref name="userId"/> is a member (active, or active but switched to another company) of the staff company <see cref="AiOptions.StaffCompanyId"/>.
		/// False when the setting is not configured.
		/// </summary>
		Task<bool> IsStaffAsync(int userId, CancellationToken cancellationToken);

		/// <summary>
		/// True when the user's role in <paramref name="companyId"/> is the system role named <see cref="AiOptions.AdminRoleName"/> (a company's own role of that
		/// name does not count) and the membership is not suspended or ended. False when no such role exists.
		/// </summary>
		Task<bool> IsAdministratorAsync(int userId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The two role checks of the AI features. They are the agreed exceptions to "no role checks on endpoints" (14 Dec 2026): staff-only screens of Ask Bart,
	/// and the AI Agent's administration (skills, settings, buying credits).
	/// </summary>
	public sealed class AiAccessService : IAiAccessService
	{
		public AiAccessService(IRepository repository, IOptions<AiOptions> options)
		{
			mRepository = repository;
			mOptions = options.Value;
		}

		public async Task<bool> IsStaffAsync(int userId, CancellationToken cancellationToken)
		{
			if (mOptions.StaffCompanyId is not { } staffCompanyId) return false;
			return await mRepository.GetQueryable<User2Company>(m => m.UserId == userId && m.CompanyId == staffCompanyId
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AnyAsync(cancellationToken);
		}

		public async Task<bool> IsAdministratorAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var name = mOptions.AdminRoleName?.Trim();
			if (string.IsNullOrEmpty(name)) return false;
			var roleId = await membershipRoleAsync(userId, companyId, cancellationToken);
			if (roleId == null) return false;
			// Role names have no case-insensitive collation; the system roles are few, so they are compared in memory (as Join does).
			var systemRoles = await mRepository.GetQueryable<PermissionRole>(r => r.CompanyId == null).AsNoTracking()
				.Select(r => new { r.Id, r.Name }).ToListAsync(cancellationToken);
			return systemRoles.Any(r => r.Id == roleId && string.Equals(r.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
		}

		private async Task<int?> membershipRoleAsync(int userId, int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<User2Company>(m => m.UserId == userId && m.CompanyId == companyId
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking()
				.Select(m => (int?)m.PermissionRoleId)
				.FirstOrDefaultAsync(cancellationToken);

		private readonly IRepository mRepository;
		private readonly AiOptions mOptions;
	}
}
