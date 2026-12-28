namespace api_server.SignupReview
{
	/// <summary>The hints of a signup and the form of a competitor domain. Nothing happens by itself because of a flag.</summary>
	public static class SignupRules
	{
		public const string Competitor = "competitor";
		public const string FreeEmail = "free-email";
		public const string DuplicatePhone = "duplicate-phone";

		public static readonly string[] FreeEmailDomains =
			["gmail.com", "yahoo.com", "outlook.com", "hotmail.com", "aol.com", "icloud.com", "proton.me", "protonmail.com", "live.com", "msn.com", "gmx.com", "mail.com"];

		/// <summary>The part after the last @, lower case, without a trailing dot; null when there is none.</summary>
		public static string? EmailDomain(string? email)
		{
			var at = email?.LastIndexOf('@') ?? -1;
			if (at < 0) return null;
			var domain = email![(at + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
			return domain.Length > 0 ? domain : null;
		}

		/// <summary>Whole labels only: eu.samsara.com and samsara.com match samsara.com, notsamsara.com does not.</summary>
		public static bool Matches(string domain, string listed) => domain == listed || domain.EndsWith("." + listed, StringComparison.Ordinal);

		/// <summary>The last ten digits; null with fewer than ten.</summary>
		public static string? PhoneKey(string? phone)
		{
			if (phone == null) return null;
			var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
			return digits.Length >= 10 ? digits[^10..] : null;
		}

		/// <summary>Trimmed, lower case, without a leading @ and a trailing dot; null unless it is at least two labels of letters, digits and hyphens.</summary>
		public static string? Domain(string? value)
		{
			var domain = value?.Trim().ToLowerInvariant().TrimStart('@').TrimEnd('.');
			if (string.IsNullOrEmpty(domain) || domain.Length > db_model.SignupReview.SignupReviewLimits.Domain) return null;
			var labels = domain.Split('.');
			return labels.Length >= 2 && labels.All(l => l.Length is > 0 and <= 63 && l.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) ? domain : null;
		}
	}
}
