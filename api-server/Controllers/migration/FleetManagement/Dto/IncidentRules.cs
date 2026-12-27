using System.ComponentModel.DataAnnotations;
using db_model.FleetManagement;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	/// <summary>The pure rules of incidents: validation and text. No database.</summary>
	public static class IncidentRules
	{
		/// <summary>One line without control characters, or null.</summary>
		public static string? Line(string? value) =>
			value == null ? null : WorkOrderRules.Text(new string(value.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c).ToArray()));

		/// <summary>What the email writer accepts: one bare address.</summary>
		public static bool IsBareAddress(string address)
		{
			var at = address.IndexOf('@');
			return at > 0 && at < address.Length - 1 && address.IndexOf('@', at + 1) < 0
				&& !address.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '<' or '>' or ',' or ';');
		}

		public static IEnumerable<ValidationResult> Validate(IncidentCreateDto d)
		{
			var r = new List<ValidationResult>();
			if (d.TypeId is not { } type || type < 1 || type > IncidentType.Max) Add(r, "TypeId", "Choose an incident type.");
			Required(r, "Summary", d.Summary, IncidentLimits.Summary, "Add a short summary.");
			if (d.IncidentDate is not { } date) Add(r, "IncidentDate", "Enter the date of the incident.");
			else Date(r, date);
			if (d.SeverityId is { } severity) Choice(r, "SeverityId", "severity", severity, IncidentSeverity.Max);
			Required(r, "Location", d.Location, IncidentLimits.Location, "Enter the location.");
			Required(r, "Description", d.Description, IncidentLimits.Description, "Describe what happened.");
			Length(r, "ReportedBy", d.ReportedBy, IncidentLimits.Text);
			Length(r, "Witnesses", d.Witnesses, IncidentLimits.Witnesses);
			Length(r, "ThirdPartyName", d.ThirdPartyName, IncidentLimits.Text);
			Length(r, "ThirdPartyPhone", d.ThirdPartyPhone, IncidentLimits.Text);
			Length(r, "ThirdPartyInsurance", d.ThirdPartyInsurance, IncidentLimits.Text);
			Length(r, "InjuryDetails", d.InjuryDetails, IncidentLimits.InjuryDetails);
			Length(r, "AuthorityReportNumber", d.AuthorityReportNumber, IncidentLimits.Text);
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(IncidentPatchDto d)
		{
			var r = new List<ValidationResult>();
			if (string.IsNullOrWhiteSpace(d.Version)) Add(r, "Version", "Version is required and must be the Version of the incident as loaded.");
			if (d.TypeId.IsSet) Choice(r, "TypeId", "incident type", d.TypeId.Value, IncidentType.Max);
			if (d.Summary.IsSet) Required(r, "Summary", d.Summary.Value, IncidentLimits.Summary, "Add a short summary.");
			if (d.IncidentDate.IsSet) Date(r, d.IncidentDate.Value);
			if (d.SeverityId.IsSet) Choice(r, "SeverityId", "severity", d.SeverityId.Value, IncidentSeverity.Max);
			if (d.StatusId.IsSet) Choice(r, "StatusId", "status", d.StatusId.Value, IncidentStatus.Max);
			if (d.Location.IsSet) Required(r, "Location", d.Location.Value, IncidentLimits.Location, "Enter the location.");
			if (d.Description.IsSet) Required(r, "Description", d.Description.Value, IncidentLimits.Description, "Describe what happened.");
			Length(r, "ReportedBy", d.ReportedBy.Value, IncidentLimits.Text);
			Length(r, "Witnesses", d.Witnesses.Value, IncidentLimits.Witnesses);
			Length(r, "ThirdPartyName", d.ThirdPartyName.Value, IncidentLimits.Text);
			Length(r, "ThirdPartyPhone", d.ThirdPartyPhone.Value, IncidentLimits.Text);
			Length(r, "ThirdPartyInsurance", d.ThirdPartyInsurance.Value, IncidentLimits.Text);
			Length(r, "InjuryDetails", d.InjuryDetails.Value, IncidentLimits.InjuryDetails);
			Length(r, "AuthorityReportNumber", d.AuthorityReportNumber.Value, IncidentLimits.Text);
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(IncidentDepartmentsPatchDto d)
		{
			var r = new List<ValidationResult>();
			if (d.Departments == null || d.Departments.Count == 0 || d.Departments.Any(x => x == null || x.DepartmentId < 1 || x.DepartmentId > IncidentDepartment.Max)
				|| d.Departments.Select(x => x.DepartmentId).Distinct().Count() != d.Departments.Count)
			{
				Add(r, "Departments", "Choose departments from the list, each once.");
				return r;
			}
			// The field names carry the department, so the form can put the message at its row.
			foreach (var x in d.Departments)
			{
				Length(r, $"ContactName{x.DepartmentId}", x.ContactName, IncidentLimits.Text);
				if (WorkOrderRules.Text(x.Email) is { } email && (email.Length > IncidentLimits.Text || !IsBareAddress(email)))
					Add(r, $"Email{x.DepartmentId}", "Enter one email address.");
			}
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(IncidentShareCreateDto d)
		{
			var r = new List<ValidationResult>();
			if (d.DepartmentIds == null || d.DepartmentIds.Count == 0 || d.DepartmentIds.Count > IncidentDepartment.Max
				|| d.DepartmentIds.Any(i => i < 1 || i > IncidentDepartment.Max))
				Add(r, "DepartmentIds", "Select at least one department to share with.");
			Length(r, "Note", d.Note, IncidentLimits.Note);
			return r;
		}

		private static void Add(List<ValidationResult> r, string field, string text) => r.Add(new ValidationResult(text, [field]));

		private static void Required(List<ValidationResult> r, string field, string? value, int max, string missing)
		{
			if (WorkOrderRules.Text(value) is null) Add(r, field, missing);
			else Length(r, field, value, max);
		}

		private static void Length(List<ValidationResult> r, string field, string? value, int max)
		{
			if (WorkOrderRules.Text(value) is { } text && text.Length > max) Add(r, field, $"Use at most {max} characters.");
		}

		private static void Choice(List<ValidationResult> r, string field, string label, short value, short max)
		{
			if (value < 1 || value > max) Add(r, field, $"Choose a {label}.");
		}

		private static void Date(List<ValidationResult> r, DateOnly date)
		{
			if (date.Year < IncidentLimits.MinYear) Add(r, "IncidentDate", $"Use a date from {IncidentLimits.MinYear}.");
		}
	}
}
