using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq.Expressions;
using db_model.FleetManagement;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	public static class WorkOrderAction
	{
		public const short Schedule = 1;
		public const short SendToTechnician = 2;
		public const short Complete = 3;
		public const short Archive = 4;
	}

	/// <summary>The pure rules of maintenance orders: validation, text, the version token and reading the CSV values. No database.</summary>
	public static class WorkOrderRules
	{
		public const string DueRisk = "risk";

		/// <summary>The dashboard's SLA Risk: not completed, not archived, due today or earlier.</summary>
		public static Expression<Func<FleetWorkOrder, bool>> SlaRisk(DateOnly today) =>
			o => o.StatusId != WorkOrderStatus.Completed && o.StatusId != WorkOrderStatus.Archived && o.DueDate != null && o.DueDate <= today;

		/// <summary>The category names of the CSV file, by id from 1.</summary>
		private static readonly string[] Categories = ["Brakes", "Engine", "Transmission", "Electrical", "HVAC", "Tires", "Suspension", "Body", "Fluids", "Hydraulics", "Safety Equipment", "Other"];
		private static readonly string[] Priorities = ["Low", "Medium", "High", "Critical"];
		private static readonly string[] DateFormats = ["yyyy-MM-dd", "M/d/yyyy"];

		public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		public static string Version(DateTime latestUpdate) => DateTime.SpecifyKind(latestUpdate, DateTimeKind.Utc).Ticks.ToString(CultureInfo.InvariantCulture);

		public static short? CategoryByName(string name) => Array.FindIndex(Categories, c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? (short)(i + 1) : null;

		public static short? PriorityByName(string name) => Array.FindIndex(Priorities, c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? (short)(i + 1) : null;

		/// <summary>yyyy-MM-dd or M/d/yyyy, within the allowed years.</summary>
		public static DateOnly? ImportDate(string text) =>
			DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && YearOk(date) ? date : null;

		private static bool YearOk(DateOnly date) => date.Year is >= WorkOrderLimits.MinYear and <= WorkOrderLimits.MaxYear;

		public static IEnumerable<ValidationResult> Validate(WorkOrderCreateDto d)
		{
			var r = new List<ValidationResult>();
			if (d.AssetId is not > 0) Add(r, "AssetId", "Choose an asset.");
			Title(r, d.Title);
			if (d.StatusId is { } status) Choice(r, "StatusId", "status", status, WorkOrderStatus.Max);
			if (d.PriorityId is { } priority) Choice(r, "PriorityId", "priority", priority, WorkOrderPriority.Max);
			if (d.SourceId is { } source) Choice(r, "SourceId", "source", source, WorkOrderSource.Max);
			if (d.CategoryId is { } category) Choice(r, "CategoryId", "category", category, WorkOrderCategory.Max);
			if (d.RepairTypeId is { } repair) Choice(r, "RepairTypeId", "repair type", repair, WorkOrderRepairType.Max);
			if (d.ServiceLocationId is { } location) Choice(r, "ServiceLocationId", "service location", location, WorkOrderServiceLocation.Max);
			Length(r, "Vendor", d.Vendor, WorkOrderLimits.Vendor);
			Length(r, "PoNumber", d.PoNumber, WorkOrderLimits.PoNumber);
			Date(r, "DueDate", d.DueDate);
			Date(r, "ScheduledDate", d.ScheduledDate);
			Amount(r, "EstimatedHours", d.EstimatedHours, WorkOrderLimits.MaxHours);
			Amount(r, "EstimatedParts", d.EstimatedParts, WorkOrderLimits.MaxMoney);
			Amount(r, "EstimatedLabor", d.EstimatedLabor, WorkOrderLimits.MaxMoney);
			Length(r, "Description", d.Description, WorkOrderLimits.Description);
			Symptoms(r, d.SymptomIds);
			Length(r, "DtcCodes", d.DtcCodes, WorkOrderLimits.DtcCodes);
			Meter(r, "MeterMeters", d.MeterMeters);
			Meter(r, "MeterEngineSeconds", d.MeterEngineSeconds);
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(WorkOrderFromServicesDto d)
		{
			// The asset comes from the services.
			var r = Validate((WorkOrderCreateDto)d).Where(x => !x.MemberNames.Contains("AssetId")).ToList();
			if (d.ScheduleIds == null || d.ScheduleIds.Count == 0) Add(r, "ScheduleIds", "Choose a service.");
			else if (d.ScheduleIds.Count > ServiceScheduleLimits.PageSize) Add(r, "ScheduleIds", $"At most {ServiceScheduleLimits.PageSize} services fit one order.");
			if (d.Archive is { } archive && (archive.Count > ServiceScheduleLimits.PageSize || archive.Any(a => a == null || string.IsNullOrWhiteSpace(a.Version))))
				Add(r, "Archive", "Each order to archive needs its Id and Version.");
			if (d.StatusId is not (null or WorkOrderStatus.Draft or WorkOrderStatus.Approved) && !r.Any(x => x.MemberNames.Contains("StatusId"))) Add(r, "StatusId", "A new order for services is a Draft or Approved.");
			return r;
		}

		public static IEnumerable<ValidationResult> Validate(WorkOrderPatchDto d)
		{
			var r = new List<ValidationResult>();
			if (string.IsNullOrWhiteSpace(d.Version)) Add(r, "Version", "Version is required and must be the Version of the order as loaded.");
			if (d.ActionId is { } action) Choice(r, "ActionId", "action", action, WorkOrderAction.Archive);
			if (d.AssetId.IsSet && d.AssetId.Value <= 0) Add(r, "AssetId", "Choose an asset.");
			if (d.Title.IsSet) Title(r, d.Title.Value);
			Choice(r, "StatusId", "status", d.StatusId, WorkOrderStatus.Max);
			Choice(r, "PriorityId", "priority", d.PriorityId, WorkOrderPriority.Max);
			if (d.SourceId.Value is { } source) Choice(r, "SourceId", "source", source, WorkOrderSource.Max);
			if (d.CategoryId.Value is { } category) Choice(r, "CategoryId", "category", category, WorkOrderCategory.Max);
			Choice(r, "RepairTypeId", "repair type", d.RepairTypeId, WorkOrderRepairType.Max);
			Choice(r, "ServiceLocationId", "service location", d.ServiceLocationId, WorkOrderServiceLocation.Max);
			Length(r, "Vendor", d.Vendor.Value, WorkOrderLimits.Vendor);
			Length(r, "PoNumber", d.PoNumber.Value, WorkOrderLimits.PoNumber);
			Date(r, "DueDate", d.DueDate.Value);
			Date(r, "ScheduledDate", d.ScheduledDate.Value);
			Amount(r, "EstimatedHours", d.EstimatedHours.Value, WorkOrderLimits.MaxHours);
			Amount(r, "ActualHours", d.ActualHours.Value, WorkOrderLimits.MaxHours);
			Amount(r, "EstimatedParts", d.EstimatedParts.Value, WorkOrderLimits.MaxMoney);
			Amount(r, "EstimatedLabor", d.EstimatedLabor.Value, WorkOrderLimits.MaxMoney);
			Amount(r, "ActualParts", d.ActualParts.Value, WorkOrderLimits.MaxMoney);
			Amount(r, "ActualLabor", d.ActualLabor.Value, WorkOrderLimits.MaxMoney);
			Length(r, "Description", d.Description.Value, WorkOrderLimits.Description);
			Symptoms(r, d.SymptomIds.Value);
			Length(r, "DtcCodes", d.DtcCodes.Value, WorkOrderLimits.DtcCodes);
			Length(r, "CompletionNotes", d.CompletionNotes.Value, WorkOrderLimits.CompletionNotes);
			Meter(r, "MeterMeters", d.MeterMeters.Value);
			Meter(r, "MeterEngineSeconds", d.MeterEngineSeconds.Value);
			return r;
		}

		private static void Add(List<ValidationResult> r, string field, string text) => r.Add(new ValidationResult(text, [field]));

		private static void Title(List<ValidationResult> r, string? title)
		{
			if (Text(title) is null) Add(r, "Title", "Enter a title.");
			else Length(r, "Title", title, WorkOrderLimits.Title);
		}

		private static void Choice(List<ValidationResult> r, string field, string label, short value, short max)
		{
			if (value < 1 || value > max) Add(r, field, $"Choose a {label}.");
		}

		private static void Choice(List<ValidationResult> r, string field, string label, Optional<short> value, short max)
		{
			if (value.IsSet) Choice(r, field, label, value.Value, max);
		}

		private static void Length(List<ValidationResult> r, string field, string? value, int max)
		{
			if (Text(value) is { } text && text.Length > max) Add(r, field, $"Use at most {max} characters.");
		}

		private static void Date(List<ValidationResult> r, string field, DateOnly? value)
		{
			if (value is { } date && !YearOk(date)) Add(r, field, $"Use a date from {WorkOrderLimits.MinYear} to {WorkOrderLimits.MaxYear}.");
		}

		private static void Amount(List<ValidationResult> r, string field, decimal? value, decimal max)
		{
			if (value is { } v && (v < 0 || v > max || decimal.Round(v, 2) != v)) Add(r, field, $"Use a number from 0 to {max.ToString("N2", CultureInfo.InvariantCulture)} with at most 2 decimals.");
		}

		private static void Meter(List<ValidationResult> r, string field, double? value)
		{
			if (value is { } v && (!double.IsFinite(v) || v < 0 || v > WorkOrderLimits.MaxMeter)) Add(r, field, "Use a reading of 0 or more.");
		}

		private static void Symptoms(List<ValidationResult> r, List<short>? ids)
		{
			if (ids != null && ids.Any(i => i < 1 || i > WorkOrderSymptom.Max)) Add(r, "SymptomIds", "Choose symptoms from the list.");
		}
	}
}
