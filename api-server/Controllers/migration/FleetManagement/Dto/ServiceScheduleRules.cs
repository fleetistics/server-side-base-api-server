using System.Globalization;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>The rules of a service schedule, checked on the whole record so create and change answer alike. No database.</summary>
	public static class ServiceScheduleRules
	{
		/// <summary>The problems by field; empty when the schedule can be saved.</summary>
		/// <param name="today">The company's day; a changed last service date may not be after it.</param>
		public static Dictionary<string, string[]> Check(FleetServiceSchedule s, DateOnly today, bool dateChanged)
		{
			var errors = new Dictionary<string, string[]>();
			void Add(string field, string text) => errors.TryAdd(field, [text]);

			if (string.IsNullOrWhiteSpace(s.Task)) Add("Task", "Enter a task.");
			else if (s.Task.Length > ServiceScheduleLimits.Task) Add("Task", $"Use at most {ServiceScheduleLimits.Task} characters.");
			if (s.CategoryId is < 1 or > WorkOrderCategory.Max) Add("CategoryId", "Choose a category.");
			if (s.PriorityId is < 1 or > WorkOrderPriority.Max) Add("PriorityId", "Choose a priority.");
			if (s.EstimatedHours is { } hours && (hours < 0 || hours > WorkOrderLimits.MaxHours || decimal.Round(hours, 2) != hours))
				Add("EstimatedHours", $"Use a number from 0 to {WorkOrderLimits.MaxHours.ToString("N2", CultureInfo.InvariantCulture)} with at most 2 decimals.");

			if (s.TimeValue == null && s.DistanceIntervalMeters == null && s.EngineIntervalSeconds == null) Add("TimeValue", "Set at least one interval.");

			if (s.TimeValue is { } value)
			{
				if (s.TimeUnitId is not (ServiceTimeUnit.Days or ServiceTimeUnit.Months)) Add("TimeUnitId", "Choose days or months.");
				else
				{
					var max = s.TimeUnitId == ServiceTimeUnit.Months ? ServiceScheduleLimits.MaxMonths : ServiceScheduleLimits.MaxDays;
					if (value < 1 || value > max) Add("TimeValue", $"Use a whole number from 1 to {max}.");
				}
				if (s.LastServiceDate == null) Add("LastServiceDate", "Enter the date of the last service.");
			}
			if (s.LastServiceDate is { } date && (date.Year < WorkOrderLimits.MinYear || date.Year > WorkOrderLimits.MaxYear))
				Add("LastServiceDate", $"Use a date from {WorkOrderLimits.MinYear} to {WorkOrderLimits.MaxYear}.");
			else if (dateChanged && s.LastServiceDate > today) Add("LastServiceDate", "The last service cannot be after today.");

			Meter("DistanceIntervalMeters", s.DistanceIntervalMeters, "LastServiceMeters", s.LastServiceMeters, "Enter the odometer at the last service.");
			Meter("EngineIntervalSeconds", s.EngineIntervalSeconds, "LastServiceEngineSeconds", s.LastServiceEngineSeconds, "Enter the engine hours at the last service.");
			return errors;

			void Meter(string intervalField, double? interval, string lastField, double? last, string missing)
			{
				if (interval is { } i && (!double.IsFinite(i) || i <= 0 || i > WorkOrderLimits.MaxMeter)) Add(intervalField, "Use a number greater than 0.");
				if (interval != null && last == null) Add(lastField, missing);
				if (last is { } l && (!double.IsFinite(l) || l < 0 || l > WorkOrderLimits.MaxMeter)) Add(lastField, "Use a reading of 0 or more.");
			}
		}
	}
}
