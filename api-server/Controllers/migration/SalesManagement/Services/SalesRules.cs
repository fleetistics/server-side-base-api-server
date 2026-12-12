using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using db_model.SalesManagement;
using Npgsql;

namespace api_server.SalesManagement
{
	/// <summary>The rules of the Sales bodies and queries, and the version token. Pure. The DTOs carry no validation attributes: every rule is here so all errors come back at once.</summary>
	public static class SalesRules
	{
		public static readonly string[] PipelineSorts = ["company", "contact", "stage", "temperature", "value", "fleet", "owner", "source", "lastContact", "added"];
		public static readonly string[] OpportunitySorts = ["closeDate", "name", "company", "stage", "probability", "amount", "owner"];
		public static readonly string[] Tabs = ["open", "won", "lost", "all"];
		private static readonly short[] PipelineStages = [PipelineStage.Prospect, PipelineStage.Lead, PipelineStage.Customer, PipelineStage.Inactive];
		private static readonly short[] Temperatures = [PipelineTemperature.Hot, PipelineTemperature.Warm, PipelineTemperature.Cold];

		public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		public static IEnumerable<ValidationResult> CheckPipelineStage(short id, string field)
		{
			if (!PipelineStages.Contains(id)) yield return new ValidationResult("StageId is not a known stage.", [field]);
		}

		public static IEnumerable<ValidationResult> CheckOpportunityStage(short id, string field)
		{
			if (id < OpportunityStage.Qualification || id > OpportunityStage.ClosedLost) yield return new ValidationResult("StageId is not a known stage.", [field]);
		}

		public static IEnumerable<ValidationResult> Check(SalesCompanyQuery q)
		{
			foreach (var e in Search(q.Search)) yield return e;
			if (q.Limit < 1 || q.Limit > SalesLimits.PickerMax) yield return new ValidationResult($"Limit must be between 1 and {SalesLimits.PickerMax}.", ["Limit"]);
		}

		public static IEnumerable<ValidationResult> Check(PipelineListQuery q)
		{
			foreach (var e in Search(q.Search)) yield return e;
			if (q.StageId is { } s && !PipelineStages.Contains(s)) yield return new ValidationResult("StageId is not a known stage.", ["StageId"]);
			if (q.Sort != null && !PipelineSorts.Contains(q.Sort)) yield return new ValidationResult("Sort is not a known sort key.", ["Sort"]);
			if (q.Page < 1) yield return new ValidationResult("Page must be 1 or more.", ["Page"]);
			if (q.PageSize < 1 || q.PageSize > SalesLimits.MaxPageSizeBoard) yield return new ValidationResult($"PageSize must be between 1 and {SalesLimits.MaxPageSizeBoard}.", ["PageSize"]);
		}

		public static IEnumerable<ValidationResult> Check(PipelineSummaryQuery q) => Search(q.Search);

		public static IEnumerable<ValidationResult> Check(OpportunityListQuery q)
		{
			foreach (var e in Search(q.Search)) yield return e;
			if (q.Tab != null && !Tabs.Contains(q.Tab)) yield return new ValidationResult("Tab must be open, won, lost or all.", ["Tab"]);
			if (q.Sort != null && !OpportunitySorts.Contains(q.Sort)) yield return new ValidationResult("Sort is not a known sort key.", ["Sort"]);
			if (q.Page < 1) yield return new ValidationResult("Page must be 1 or more.", ["Page"]);
			if (q.PageSize < 1 || q.PageSize > SalesLimits.MaxPageSizeOpp) yield return new ValidationResult($"PageSize must be between 1 and {SalesLimits.MaxPageSizeOpp}.", ["PageSize"]);
		}

		public static IEnumerable<ValidationResult> Check(PipelineEntryCreateDto d)
		{
			if ((d.CompanyId == null) == (d.NewCompany == null)) yield return new ValidationResult("Give either an existing company or a new company.", ["CompanyId"]);
			if (d.NewCompany != null) foreach (var e in CheckNewCompany(d.NewCompany)) yield return e;
			foreach (var e in CheckEntryFields(d.StageId, d.TemperatureId, d.EstimatedValue, d.Notes)) yield return e;
		}

		public static IEnumerable<ValidationResult> Check(PipelineEntryPutDto d)
		{
			if (!TryParseVersion(d.Version, out _)) yield return new ValidationResult("Version is required and must be the Version of the entry as loaded.", ["Version"]);
			foreach (var e in CheckEntryFields(d.StageId, d.TemperatureId, d.EstimatedValue, d.Notes)) yield return e;
		}

		private static IEnumerable<ValidationResult> CheckEntryFields(short stageId, short temperatureId, decimal? value, string? notes)
		{
			foreach (var e in CheckPipelineStage(stageId, "StageId")) yield return e;
			if (!Temperatures.Contains(temperatureId)) yield return new ValidationResult("TemperatureId is not a known temperature.", ["TemperatureId"]);
			if (value is { } v) foreach (var e in Money(v, "EstimatedValue")) yield return e;
			foreach (var e in Text(notes, "Notes", SalesLimits.Notes, false)) yield return e;
		}

		private static IEnumerable<ValidationResult> CheckNewCompany(PipelineNewCompanyDto n)
		{
			const string p = "NewCompany.";
			foreach (var e in Text(n.Name, p + "Name", SalesLimits.Name, true)) yield return e;
			foreach (var e in Text(n.ContactFirstName, p + "ContactFirstName", 100, false)) yield return e;
			foreach (var e in Text(n.ContactLastName, p + "ContactLastName", 100, false)) yield return e;
			foreach (var e in Text(n.ContactTitle, p + "ContactTitle", 200, false)) yield return e;
			foreach (var e in Text(n.ContactEmail, p + "ContactEmail", 320, false)) yield return e;
			foreach (var e in Text(n.ContactPhone, p + "ContactPhone", 60, false)) yield return e;
			foreach (var e in Text(n.City, p + "City", 120, false)) yield return e;
			var email = Normalize(n.ContactEmail);
			if (email != null && email.Length <= 320 && !(MailAddress.TryCreate(email, out var parsed) && parsed.Address == email && email.Contains('@')))
				yield return new ValidationResult("Enter a valid email address.", [p + "ContactEmail"]);
			var anyContact = Normalize(n.ContactLastName) != null || Normalize(n.ContactTitle) != null || email != null || Normalize(n.ContactPhone) != null;
			if (anyContact && Normalize(n.ContactFirstName) == null) yield return new ValidationResult("Enter the contact's first name.", [p + "ContactFirstName"]);
			if (n.FleetVehicles is < 0) yield return new ValidationResult("FleetVehicles cannot be negative.", [p + "FleetVehicles"]);
		}

		public static IEnumerable<ValidationResult> Check(OpportunityWriteDto d)
		{
			foreach (var e in Text(d.Name, "Name", SalesLimits.Name, true)) yield return e;
			foreach (var e in CheckOpportunityStage(d.StageId, "StageId")) yield return e;
			if (d.CompanyId <= 0) yield return new ValidationResult("CompanyId is required.", ["CompanyId"]);
			if (d.Amount is { } a) foreach (var e in Money(a, "Amount")) yield return e;
			if (d.CloseDate is not { } c) yield return new ValidationResult("CloseDate is required.", ["CloseDate"]);
			else if (c.Year < 2000 || c.Year > 2100) yield return new ValidationResult("CloseDate must be between the years 2000 and 2100.", ["CloseDate"]);
			if (d.ProductIds is { } ids)
			{
				if (ids.Count > SalesLimits.MaxProducts) yield return new ValidationResult($"At most {SalesLimits.MaxProducts} products.", ["ProductIds"]);
				else if (ids.Distinct().Count() != ids.Count) yield return new ValidationResult("A product may be added only once.", ["ProductIds"]);
			}
		}

		private static IEnumerable<ValidationResult> Search(string? search)
		{
			if (search != null && search.Trim().Length > SalesLimits.MaxSearch) yield return new ValidationResult($"Search must be at most {SalesLimits.MaxSearch} characters.", ["Search"]);
		}

		private static IEnumerable<ValidationResult> Money(decimal value, string field)
		{
			if (value < 0 || value > SalesLimits.MaxMoney) yield return new ValidationResult($"{field} must be between 0 and 1,000,000,000.00.", [field]);
			else if (decimal.Round(value, 2) != value) yield return new ValidationResult($"{field} may have at most 2 decimals.", [field]);
		}

		private static IEnumerable<ValidationResult> Text(string? raw, string field, int limit, bool required)
		{
			var name = field.Split('.').Last();
			if (raw == null) { if (required) yield return new ValidationResult($"{name} is required.", [field]); yield break; }
			if (raw.Length > limit + SalesLimits.RawSlack) { yield return new ValidationResult($"{name} must be at most {limit} characters.", [field]); yield break; }
			var length = raw.Trim().Length;
			if (length == 0 && required) yield return new ValidationResult($"{name} is required.", [field]);
			else if (length > limit) yield return new ValidationResult($"{name} must be at most {limit} characters.", [field]);
		}

		/// <summary>The outcome a violated constraint stands for; null for any other database error (it stays a 500).</summary>
		public static SalesOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_sales_pipeline_entry_company") => SalesOutcome.AlreadyInPipeline,
			_ => null,
		};

		/// <summary>The exact version token: the UTC LatestUpdate as ticks, in decimal.</summary>
		public static string Version(DateTime latestUpdate) => DateTime.SpecifyKind(latestUpdate, DateTimeKind.Utc).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

		public static bool TryParseVersion(string? text, out long ticks)
		{
			ticks = 0;
			return !string.IsNullOrWhiteSpace(text) && long.TryParse(text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ticks) && ticks > 0;
		}

		public static string? SearchTerm(string? search) => Normalize(search)?.ToLowerInvariant();
	}
}
