using api_server.Auth;
using db_model.Auth;

namespace api_server.Security
{
	/// <summary>The sign-in rules that apply to one person, the strictest of every company they belong to.</summary>
	/// <param name="RememberDevice">How long a trusted device skips the code.</param>
	/// <param name="CodeFrom">When a code starts (or started) to be required by a company; null when no company requires one.</param>
	/// <param name="CodeRequired">A company requires a code now.</param>
	public sealed record SecurityPolicy(int MinLength, bool RequireUpperAndLowerCase, bool RequireNumber, bool RequireSymbol, int HistoryCount, TimeSpan RememberDevice, DateTime? CodeFrom, bool CodeRequired);

	/// <summary>The combining and the date arithmetic of the company sign-in rules. No database, no clock.</summary>
	public static class SecurityPolicyRules
	{
		/// <summary>When the company's requirement starts to apply; null when it is off or was never switched on.</summary>
		public static DateTime? CodeFrom(TwoFactorSettings twoFactor) =>
			twoFactor.Required && twoFactor.RequiredSinceUtc is { } since ? since.AddDays(Math.Max(0, twoFactor.EnrollmentGraceDays)) : null;

		/// <param name="settings">One document per company of the person, or the system one for a person without a company.</param>
		public static SecurityPolicy Combine(IReadOnlyCollection<SecuritySettings> settings, TimeSpan deviceLifetime, DateTime now)
		{
			var minLength = PasswordPolicy.MinLength;
			bool upperLower = false, number = false, symbol = false;
			var history = 0;
			var remember = deviceLifetime;
			DateTime? codeFrom = null;
			foreach (var s in settings)
			{
				minLength = Math.Max(minLength, s.Password.MinLength);
				upperLower |= s.Password.RequireUpperAndLowerCase;
				number |= s.Password.RequireNumber;
				symbol |= s.Password.RequireSymbol;
				history = Math.Max(history, s.Password.HistoryCount);
				var days = TimeSpan.FromDays(Math.Max(0, s.TwoFactor.RememberDeviceDays));
				if (days < remember) remember = days;
				// Per company: the date of one must not be combined with the grace period of another.
				if (CodeFrom(s.TwoFactor) is { } from && (codeFrom == null || from < codeFrom)) codeFrom = from;
			}
			return new(Math.Min(minLength, PasswordPolicy.MaxLength), upperLower, number, symbol, history, remember, codeFrom, codeFrom <= now);
		}

		/// <summary>The messages of <see cref="PasswordPolicy"/> with those of the company rules; the stricter minimum replaces the general one.</summary>
		public static IReadOnlyList<string> PasswordErrors(IReadOnlyList<string> general, SecurityPolicy policy, string? password)
		{
			if (string.IsNullOrEmpty(password)) return general;
			var errors = general.ToList();
			if (policy.MinLength > PasswordPolicy.MinLength && password.Length < policy.MinLength)
			{
				errors.Remove($"Password must be at least {PasswordPolicy.MinLength} characters long.");
				errors.Add($"Password must be at least {policy.MinLength} characters long.");
			}
			if (policy.RequireUpperAndLowerCase && !(password.Any(char.IsUpper) && password.Any(char.IsLower))) errors.Add("Password must contain an upper-case and a lower-case letter.");
			if (policy.RequireNumber && !password.Any(char.IsDigit)) errors.Add("Password must contain a number.");
			if (policy.RequireSymbol && !password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c))) errors.Add("Password must contain a symbol.");
			return errors;
		}
	}
}
