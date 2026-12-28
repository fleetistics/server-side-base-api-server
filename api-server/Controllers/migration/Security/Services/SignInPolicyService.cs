using System.Text.Json;
using api_server.AccountAccess;
using api_server.Mfa;
using api_server.Services.Notifications;
using db_model.AuditLogs;
using db_model.Auth;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace api_server.Security
{
	public enum SignInPolicyOutcome { Done, Invalid, Changed }

	public sealed record SignInPolicyResult(SignInPolicyOutcome Outcome, SignInPolicyDto? Value = null, Dictionary<string, string[]>? Errors = null);

	public interface ISignInPolicyService
	{
		Task<SignInPolicyDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<SignInPolicyResult> SaveAsync(int companyId, int userId, int sessionId, SignInPolicySaveDto request, CancellationToken cancellationToken);
		Task<SignInPeoplePageDto> PeopleAsync(int companyId, string? search, int page, CancellationToken cancellationToken);
	}

	/// <summary>The page "Security Settings": the company's own sign-in rules and where its people stand. Every query is scoped to the company of the session.</summary>
	public sealed class SignInPolicyService(IRepository repository, SecurityPolicyService policies, IOptions<MfaOptions> mfa, TimeProvider time) : ISignInPolicyService
	{
		private const int PageSize = 20;
		private const int NamesShown = 20;

		private static readonly int[] MinLengths = [8, 10, 12, 14, 16];
		private static readonly int[] HistoryCounts = [0, 3, 5, 10];
		private static readonly int[] GracePeriods = [3, 7, 14];
		private static readonly int[] RememberDays = [0, 7, 14, 30];

		// Active members of the company whose user is Active.
		private IQueryable<User> Members(int companyId)
		{
			var memberships = repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
				&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking();
			return repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking().Where(u => memberships.Any(m => m.UserId == u.Id));
		}

		// The company's row, else the system one, else the defaults.
		private async Task<(SettingsEntry? Own, SecuritySettings Settings)> LoadAsync(int companyId, CancellationToken cancellationToken)
		{
			var rows = await repository.GetQueryable<SettingsEntry>(e => e.CompanyId == null || e.CompanyId == companyId).ToListAsync(cancellationToken);
			var own = rows.FirstOrDefault(e => e.CompanyId == companyId);
			var row = own ?? rows.FirstOrDefault(e => e.CompanyId == null);
			return (own, row is null ? new SecuritySettings() : SecuritySettings.FromJson(row.Value));
		}

		private static string? Version(SettingsEntry? own) => own is null ? null : api_server.FleetManagement.WorkOrderRules.Version(own.LatestUpdate);

		// A requirement without a date is not enforced, so the page shows it as off.
		private static SignInPolicyValuesDto Values(SecuritySettings s) => new()
		{
			MinLength = s.Password.MinLength,
			RequireUpperAndLowerCase = s.Password.RequireUpperAndLowerCase,
			RequireNumber = s.Password.RequireNumber,
			RequireSymbol = s.Password.RequireSymbol,
			HistoryCount = s.Password.HistoryCount,
			TwoFactorRequired = SecurityPolicyRules.CodeFrom(s.TwoFactor) != null,
			GracePeriodDays = s.TwoFactor.EnrollmentGraceDays,
			RememberDeviceDays = s.TwoFactor.RememberDeviceDays,
		};

		private sealed record Readiness(int Ready, int ToConfirm, List<string> WithoutAddress);

		// Every member is in exactly one: without a usable address (whatever else they have), ready, or still to be confirmed.
		private async Task<Readiness> ReadinessAsync(int companyId, CancellationToken cancellationToken)
		{
			var people = await Members(companyId).OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
				.Select(u => new { u.DisplayName, u.Email, u.IsEmailVerified, u.IsMfaEnabled }).ToListAsync(cancellationToken);
			var usable = people.ToLookup(p => UserEmailDestinationResolver.IsBareAddress(p.Email?.Trim()));
			var ready = usable[true].Count(p => p.IsEmailVerified == true || p.IsMfaEnabled == true);
			return new(ready, usable[true].Count() - ready, usable[false].Select(p => p.DisplayName ?? "").ToList());
		}

		public async Task<SignInPolicyDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var (own, settings) = await LoadAsync(companyId, cancellationToken);
			var caller = await repository.GetQueryable<User>(u => u.Id == userId).AsNoTracking()
				.Select(u => new { u.Email, u.IsEmailVerified, u.IsMfaEnabled }).FirstOrDefaultAsync(cancellationToken);
			var readiness = await ReadinessAsync(companyId, cancellationToken);
			var address = caller?.Email?.Trim();
			var values = Values(settings);
			return new SignInPolicyDto
			{
				MinLength = values.MinLength,
				RequireUpperAndLowerCase = values.RequireUpperAndLowerCase,
				RequireNumber = values.RequireNumber,
				RequireSymbol = values.RequireSymbol,
				HistoryCount = values.HistoryCount,
				TwoFactorRequired = values.TwoFactorRequired,
				GracePeriodDays = values.GracePeriodDays,
				RememberDeviceDays = values.RememberDeviceDays,
				Version = Version(own),
				HasOwnSettings = own != null,
				RequiredSince = values.TwoFactorRequired ? settings.TwoFactor.RequiredSinceUtc : null,
				GraceEnds = SecurityPolicyRules.CodeFrom(settings.TwoFactor),
				ServerTwoFactorEnabled = mfa.Value.Enabled,
				CallerEmailConfirmed = caller?.IsEmailVerified == true,
				CallerMaskedEmail = UserEmailDestinationResolver.IsBareAddress(address) ? MfaCrypto.MaskEmail(address) : null,
				CallerHasOwnTwoFactor = caller?.IsMfaEnabled == true,
				People = readiness.Ready + readiness.ToConfirm + readiness.WithoutAddress.Count,
				PeopleReady = readiness.Ready,
				PeopleToConfirm = readiness.ToConfirm,
				WithoutAddressCount = readiness.WithoutAddress.Count,
				WithoutAddressNames = readiness.WithoutAddress.Take(NamesShown).ToList(),
			};
		}

		private static Dictionary<string, string[]> Validate(SignInPolicySaveDto r)
		{
			var errors = new Dictionary<string, string[]>();
			if (!MinLengths.Contains(r.MinLength)) errors[nameof(r.MinLength)] = ["Choose 8, 10, 12, 14 or 16."];
			if (!HistoryCounts.Contains(r.HistoryCount)) errors[nameof(r.HistoryCount)] = ["Choose off, 3, 5 or 10."];
			if (!GracePeriods.Contains(r.GracePeriodDays)) errors[nameof(r.GracePeriodDays)] = ["Choose 3, 7 or 14 days."];
			if (!RememberDays.Contains(r.RememberDeviceDays)) errors[nameof(r.RememberDeviceDays)] = ["Choose never, 7, 14 or 30 days."];
			return errors;
		}

		// Why the requirement cannot be switched on; null when it can.
		private async Task<string?> RefusalAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			if (!mfa.Value.Enabled) return "Two-factor is switched off for this server.";
			var ready = await repository.GetQueryable<User>(u => u.Id == userId && (u.IsEmailVerified == true || u.IsMfaEnabled == true)).AnyAsync(cancellationToken);
			if (!ready) return "Confirm your own email address first, so that you cannot lock yourself out.";
			var without = (await ReadinessAsync(companyId, cancellationToken)).WithoutAddress;
			if (without.Count == 0) return null;
			var more = without.Count > NamesShown ? $" and {without.Count - NamesShown} more" : "";
			var who = without.Count == 1 ? "1 person has" : $"{without.Count} people have";
			return $"{who} no usable email address and could not sign in: {string.Join(", ", without.Take(NamesShown))}{more}.";
		}

		private static List<(string Name, string Old, string New)> Changes(SignInPolicyValuesDto from, SignInPolicyValuesDto to)
		{
			static string OnOff(bool value) => value ? "on" : "off";
			static string Remember(int days) => days == 0 ? "never" : $"{days}";
			var all = new (string Name, string Old, string New)[]
			{
				("Minimum length", $"{from.MinLength}", $"{to.MinLength}"),
				("Upper and lower case", OnOff(from.RequireUpperAndLowerCase), OnOff(to.RequireUpperAndLowerCase)),
				("Number", OnOff(from.RequireNumber), OnOff(to.RequireNumber)),
				("Symbol", OnOff(from.RequireSymbol), OnOff(to.RequireSymbol)),
				("No reuse of recent passwords", from.HistoryCount == 0 ? "off" : $"{from.HistoryCount}", to.HistoryCount == 0 ? "off" : $"{to.HistoryCount}"),
				("Two-factor required", OnOff(from.TwoFactorRequired), OnOff(to.TwoFactorRequired)),
				("Grace period in days", $"{from.GracePeriodDays}", $"{to.GracePeriodDays}"),
				("Remember a device in days", Remember(from.RememberDeviceDays), Remember(to.RememberDeviceDays)),
			};
			return all.Where(c => c.Old != c.New).ToList();
		}

		public async Task<SignInPolicyResult> SaveAsync(int companyId, int userId, int sessionId, SignInPolicySaveDto request, CancellationToken cancellationToken)
		{
			var errors = Validate(request);
			if (errors.Count > 0) return new(SignInPolicyOutcome.Invalid, Errors: errors);

			var (own, settings) = await LoadAsync(companyId, cancellationToken);
			if (request.Version != Version(own)) return new(SignInPolicyOutcome.Changed);
			var before = Values(settings);
			var changes = Changes(before, request);
			if (changes.Count == 0) return new(SignInPolicyOutcome.Done, await GetAsync(companyId, userId, cancellationToken));

			if (request.TwoFactorRequired && !before.TwoFactorRequired && await RefusalAsync(companyId, userId, cancellationToken) is { } refusal)
			{
				return new(SignInPolicyOutcome.Invalid, Errors: new() { [nameof(request.TwoFactorRequired)] = [refusal] });
			}

			var now = time.GetUtcNow().UtcDateTime;
			// The document that applies now, with only the fields of this page changed.
			settings.Password.MinLength = request.MinLength;
			settings.Password.RequireUpperAndLowerCase = request.RequireUpperAndLowerCase;
			settings.Password.RequireNumber = request.RequireNumber;
			settings.Password.RequireSymbol = request.RequireSymbol;
			settings.Password.HistoryCount = request.HistoryCount;
			settings.TwoFactor.Required = request.TwoFactorRequired;
			settings.TwoFactor.RequiredSinceUtc = !request.TwoFactorRequired ? null : before.TwoFactorRequired ? settings.TwoFactor.RequiredSinceUtc : now;
			settings.TwoFactor.EnrollmentGraceDays = request.GracePeriodDays;
			settings.TwoFactor.RememberDeviceDays = request.RememberDeviceDays;

			if (own == null) repository.Create(new SettingsEntry { CompanyId = companyId, Value = settings.ToJson() });
			else own.Value = settings.ToJson();
			repository.Create(new AuditLog
			{
				Date = now,
				UserId = userId,
				CompanyId = companyId,
				UserSessionId = sessionId,
				AuditActionTypeId = AuditActionTypeSeed.SecuritySettingsChanged,
				Summary = DeviceNames.Cut(string.Join(", ", changes.Select(c => $"{c.Name} {c.Old} to {c.New}")), AuditLogsConstants.SummaryMax),
				// One object: the audit log page shows extra details only for that.
				Details = JsonSerializer.Serialize(changes.ToDictionary(c => c.Name, c => $"{c.Old} to {c.New}")),
			});
			try
			{
				await repository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				return new(SignInPolicyOutcome.Changed);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				return new(SignInPolicyOutcome.Changed);
			}
			return new(SignInPolicyOutcome.Done, await GetAsync(companyId, userId, cancellationToken));
		}

		public async Task<SignInPeoplePageDto> PeopleAsync(int companyId, string? search, int page, CancellationToken cancellationToken)
		{
			var query = Members(companyId);
			var all = await query.CountAsync(cancellationToken);
			var total = all;
			if (!string.IsNullOrWhiteSpace(search))
			{
				var like = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				query = query.Where(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName, "default"), like, "\\")
					|| (u.Email != null && EF.Functions.ILike(EF.Functions.Collate(u.Email, "default"), like, "\\")));
				total = await query.CountAsync(cancellationToken);
			}
			var people = await query.OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Skip((page - 1) * PageSize).Take(PageSize)
				.Select(u => new { u.Id, u.DisplayName, u.Email, u.IsMfaEnabled, u.IsEmailVerified }).ToListAsync(cancellationToken);
			var ids = people.Select(p => p.Id).ToList();

			var roleRows = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && ids.Contains(m.UserId)
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
				.Join(repository.GetQueryable<PermissionRole>(r => true), m => m.PermissionRoleId, r => r.Id, (m, r) => new { m.UserId, r.Name })
				.ToListAsync(cancellationToken);
			var roles = roleRows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(r => r.Name).Distinct()));
			var signIns = await repository.GetQueryable<UserSession>(s => s.CompanyId == companyId && ids.Contains(s.UserId)).AsNoTracking()
				.GroupBy(s => s.UserId).Select(g => new { g.Key, Latest = g.Max(s => (DateTime?)s.Token.CreationTime) })
				.ToDictionaryAsync(g => g.Key, g => g.Latest, cancellationToken);
			var rules = await policies.ForUsersAsync(ids, cancellationToken);

			return new SignInPeoplePageDto
			{
				All = all,
				Total = total,
				People = people.Select(p =>
				{
					var rule = rules[p.Id];
					var from = mfa.Value.Enabled ? rule.CodeFrom : null;
					var state = !UserEmailDestinationResolver.IsBareAddress(p.Email?.Trim()) ? "noAddress"
						: p.IsMfaEnabled == true ? "own"
						: from == null ? "off"
						: rule.CodeRequired ? "required" : "requiredFrom";
					return new SignInPersonDto
					{
						Id = p.Id,
						Name = p.DisplayName,
						Email = p.Email,
						Role = roles.GetValueOrDefault(p.Id),
						TwoFactor = state,
						RequiredFrom = state == "requiredFrom" ? from : null,
						EmailConfirmed = p.IsEmailVerified == true,
						LastSignIn = signIns.GetValueOrDefault(p.Id),
					};
				}).ToList(),
			};
		}
	}
}
