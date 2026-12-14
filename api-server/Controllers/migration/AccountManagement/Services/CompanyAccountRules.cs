using db_model.Companies;
using Npgsql;

namespace api_server.AccountManagement
{
	/// <summary>Pure rules of the account book: status names, the at-risk rule, the account-number fallback and the constraint mapping.</summary>
	public static class CompanyAccountRules
	{
		public const int MaxSearch = 100;
		public const int DefaultPageSize = 25;
		public const int MaxPageSize = 100;
		public const int DefaultCandidateLimit = 20;
		public const int MaxCandidateLimit = 50;

		public const string FilterAll = "all";
		public const string FilterActive = "active";
		public const string FilterAtRisk = "at-risk";
		public const string FilterSuspended = "suspended";

		public const string StatusActive = "active";
		public const string StatusAtRisk = "at-risk";
		public const string StatusSuspended = "suspended";
		public const string StatusArchived = "archived";

		public const string LinkCreated = "created";
		public const string LinkAlreadyYours = "already-yours";
		public const string LinkOtherCompany = "other-company";

		/// <summary>At risk = Active and past due above zero. Past due is the open invoices past their due date (item 15).</summary>
		public static bool IsAtRisk(short statusId, decimal pastDue) => statusId != CompanyStatus.Suspended && statusId != CompanyStatus.Archived && pastDue > 0;

		/// <summary>13 suspended, 14 archived, any other value (0, unknown) active (there is no FK on company.StatusId).</summary>
		public static string StatusOf(short statusId, decimal pastDue = 0) =>
			statusId == CompanyStatus.Suspended ? StatusSuspended : statusId == CompanyStatus.Archived ? StatusArchived : IsAtRisk(statusId, pastDue) ? StatusAtRisk : StatusActive;

		public static string NumberOf(int companyId, string? stored) => string.IsNullOrWhiteSpace(stored) ? $"ORG-{companyId:D5}" : stored;

		/// <summary>The rules of the billing settings body. One check returns every field error at once.</summary>
		public static IEnumerable<System.ComponentModel.DataAnnotations.ValidationResult> Check(AccountBillingSettingsPutDto d)
		{
			if (d.DiscountPercent < 0 || d.DiscountPercent > 100) yield return new System.ComponentModel.DataAnnotations.ValidationResult("DiscountPercent must be between 0 and 100.", ["DiscountPercent"]);
			else if (decimal.Round(d.DiscountPercent, 2) != d.DiscountPercent) yield return new System.ComponentModel.DataAnnotations.ValidationResult("DiscountPercent may have at most 2 decimals.", ["DiscountPercent"]);
			if (d.PaymentTermId < 1 || d.PaymentTermId > 5) yield return new System.ComponentModel.DataAnnotations.ValidationResult("PaymentTermId must be 1 to 5.", ["PaymentTermId"]);
			if (d.Version is not > 0) yield return new System.ComponentModel.DataAnnotations.ValidationResult("Version is required and must be the Version of the settings as loaded.", ["Version"]);
		}

		public static CompanyAccountOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_account_company_account_owner_company") => CompanyAccountOutcome.AccountAlreadyExists,
			_ => null,
		};
	}
}
