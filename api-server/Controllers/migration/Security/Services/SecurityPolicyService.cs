using api_server.Mfa;
using db_model.Auth;
using db_model.Companies;
using db_model.Security;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.Security
{
	/// <summary>
	/// The one reader of the company sign-in rules, and the keeper of the password history. Sign-in, the code flows and trusted devices use it, so it
	/// must not use them.
	/// </summary>
	public sealed class SecurityPolicyService(IRepository repository, TimeProvider time, IOptions<MfaOptions> mfa)
	{
		/// <summary>Replaced passwords kept per person, whatever the rules say now, so that a rule counts from the start.</summary>
		private const int HistoryKept = 10;

		/// <summary>The rules of every company the person is an active member of.</summary>
		public async Task<SecurityPolicy> ForUserAsync(int userId, CancellationToken cancellationToken) =>
			(await ForUsersAsync([userId], cancellationToken))[userId];

		public async Task<Dictionary<int, SecurityPolicy>> ForUsersAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
		{
			var active = repository.GetQueryable<Company>(c => c.StatusId == CompanyStatus.Active);
			var memberships = await repository.GetQueryable<User2Company>(m => userIds.Contains(m.UserId)
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking()
				.Where(m => active.Any(c => c.Id == m.CompanyId))
				.Select(m => new { m.UserId, m.CompanyId })
				.ToListAsync(cancellationToken);
			var companyIds = memberships.Select(m => m.CompanyId).Distinct().ToList();
			var rows = await repository.GetQueryable<SettingsEntry>(e => e.CompanyId == null || companyIds.Contains(e.CompanyId.Value))
				.AsNoTracking()
				.ToListAsync(cancellationToken);
			var system = rows.FirstOrDefault(e => e.CompanyId == null) is { } row ? SecuritySettings.FromJson(row.Value) : new SecuritySettings();
			var own = rows.Where(e => e.CompanyId != null).ToDictionary(e => e.CompanyId!.Value, e => SecuritySettings.FromJson(e.Value));

			var now = time.GetUtcNow().UtcDateTime;
			var byUser = memberships.ToLookup(m => m.UserId, m => own.GetValueOrDefault(m.CompanyId) ?? system);
			return userIds.Distinct().ToDictionary(id => id, id =>
			{
				var settings = byUser[id].ToList();
				return SecurityPolicyRules.Combine(settings.Count > 0 ? settings : [system], mfa.Value.TrustedDeviceLifetime, now);
			});
		}

		/// <summary>The hashes of the latest replaced passwords of the person, newest first. Never leaves the server.</summary>
		public async Task<List<string>> ReplacedPasswordsAsync(int userId, int count, CancellationToken cancellationToken) =>
			count <= 0
				? []
				: await repository.GetQueryable<UserPasswordHistory>(h => h.UserId == userId).AsNoTracking()
					.OrderByDescending(h => h.ReplacedDate).ThenByDescending(h => h.Id).Take(count)
					.Select(h => h.PasswordHash).ToListAsync(cancellationToken);

		/// <summary>Adds a password that is being replaced and drops the ones too old to matter. The caller saves.</summary>
		public async Task AddReplacedPasswordAsync(int userId, string passwordHash, CancellationToken cancellationToken)
		{
			var old = await repository.GetQueryable<UserPasswordHistory>(h => h.UserId == userId)
				.OrderByDescending(h => h.ReplacedDate).ThenByDescending(h => h.Id).Skip(HistoryKept - 1)
				.ToListAsync(cancellationToken);
			foreach (var row in old) repository.Delete(row);
			repository.Create(new UserPasswordHistory { UserId = userId, PasswordHash = passwordHash, ReplacedDate = time.GetUtcNow().UtcDateTime });
		}
	}
}
