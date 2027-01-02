using db_model.UserManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanySettings
{
	public enum CompanySettingOutcome
	{
		Done,
		/// <summary>The name is not in the fixed list. Answered as 400 <c>UnknownSetting</c>.</summary>
		UnknownSetting,
		/// <summary>The value breaks the rule of its setting; the message says which. Answered as 400 <c>InvalidSettingValue</c>.</summary>
		InvalidSettingValue,
	}

	public sealed record CompanySettingResult<T>(CompanySettingOutcome Outcome, T? Value = default, string? Message = null)
	{
		public static CompanySettingResult<T> Ok(T value) => new(CompanySettingOutcome.Done, value);
		public static CompanySettingResult<T> Fail(CompanySettingOutcome outcome, string? message = null) => new(outcome, default, message);
	}

	public interface ICompanySettingsService
	{
		/// <summary>The company's own default rows (not merged with global or user rows), ordered by name. Empty when it has none.</summary>
		Task<List<CompanySettingDto>> GetAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>
		/// Creates or updates the company default <paramref name="name"/> (UserId null, no application, no platform). A null <paramref name="value"/>
		/// removes it. Fails with UnknownSetting for a name outside the fixed list and InvalidSettingValue when the value breaks its rule.
		/// A repeated call gives the same result.
		/// </summary>
		Task<CompanySettingResult<CompanySettingDto>> PutAsync(int companyId, string name, string? value, CancellationToken cancellationToken);

		/// <summary>The company's time zone id: its own timeZone setting, or <see cref="SupportedTimeZones.DefaultId"/> when it has none (or the stored value is not a string). Never null.</summary>
		Task<string> GetTimeZoneIdAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>Owns the company tier rows of user_settings: the fixed names and the rules of their values (CompanySettingValidator).</summary>
	public sealed class CompanySettingsService : ICompanySettingsService
	{
		public CompanySettingsService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<List<CompanySettingDto>> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<UserSettings>(e => e.UserId == null && e.CompanyId == companyId
					&& e.ClientApplicationId == null && e.ClientDevicePlatformId == null && e.Value != null)
				.AsNoTracking()
				.OrderBy(e => e.Name)
				.ThenBy(e => e.Id)
				.ToListAsync(cancellationToken);
			// If a race ever left two rows for one name, the lowest Id wins (the same row PutAsync updates).
			return rows.GroupBy(e => e.Name).Select(g => new CompanySettingDto(g.First())).ToList();
		}

		public async Task<CompanySettingResult<CompanySettingDto>> PutAsync(int companyId, string name, string? value, CancellationToken cancellationToken)
		{
			if (!CompanySettingNames.IsKnown(name)) return CompanySettingResult<CompanySettingDto>.Fail(CompanySettingOutcome.UnknownSetting);

			string? canonical = null;
			if (value != null)
			{
				var check = CompanySettingValidator.Validate(name, value);
				if (!check.Ok) return CompanySettingResult<CompanySettingDto>.Fail(CompanySettingOutcome.InvalidSettingValue, check.Reason);
				canonical = check.Canonical;
				if (name == CompanySettingNames.AccountOwner)
				{
					var ownerId = int.Parse(canonical!, System.Globalization.CultureInfo.InvariantCulture);
					if (!await mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == ownerId
						&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AnyAsync(cancellationToken))
						return CompanySettingResult<CompanySettingDto>.Fail(CompanySettingOutcome.InvalidSettingValue, "Choose a member of your company.");
				}
			}

			var rows = await mRepository.GetQueryable<UserSettings>(e => e.UserId == null && e.CompanyId == companyId && e.Name == name
					&& e.ClientApplicationId == null && e.ClientDevicePlatformId == null)
				.OrderBy(e => e.Id)
				.ToListAsync(cancellationToken);

			if (canonical == null)
			{
				foreach (var row in rows) mRepository.Delete(row);
			}
			else if (rows.Count == 0)
			{
				mRepository.Create(new UserSettings { UserId = null, CompanyId = companyId, Name = name, Value = canonical });
			}
			else
			{
				rows[0].Value = canonical;
			}

			await mRepository.SaveAsync(cancellationToken);
			return CompanySettingResult<CompanySettingDto>.Ok(new CompanySettingDto { Name = name, Value = canonical });
		}

		public async Task<string> GetTimeZoneIdAsync(int companyId, CancellationToken cancellationToken)
		{
			// The same row GetAsync / PutAsync use (lowest Id wins if a race ever left two).
			var value = await mRepository.GetQueryable<UserSettings>(e => e.UserId == null && e.CompanyId == companyId && e.Name == CompanySettingNames.TimeZone
					&& e.ClientApplicationId == null && e.ClientDevicePlatformId == null && e.Value != null)
				.AsNoTracking().OrderBy(e => e.Id).Select(e => e.Value).FirstOrDefaultAsync(cancellationToken);
			if (value != null)
			{
				try
				{
					using var json = System.Text.Json.JsonDocument.Parse(value);
					if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.String && json.RootElement.GetString() is { Length: > 0 } id) return id;
				}
				catch (System.Text.Json.JsonException)
				{
					// Not JSON: counts as not set.
				}
			}
			return SupportedTimeZones.DefaultId;
		}

		private readonly IRepository mRepository;
	}
}
