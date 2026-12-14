using System.ComponentModel.DataAnnotations;
using db_model.Assets;

namespace api_server.Assets
{
	/// <summary>Status of a warranty, computed on read.</summary>
	public static class WarrantyStatus
	{
		public const short Active = 1;
		public const short ExpiringSoon = 2;
		public const short Expired = 3;
		/// <summary>The warranty has none of the three limits.</summary>
		public const short NoLimit = 4;
		/// <summary>Report rows only: the asset has no warranty.</summary>
		public const short NoCoverage = 5;
	}

	public static class WarrantyLimitKind
	{
		public const short Date = 1;
		public const short Distance = 2;
		public const short Hours = 3;
	}

	public static class WarrantyLimitState
	{
		public const short Ok = 1;
		public const short Soon = 2;
		public const short Expired = 3;
		/// <summary>A distance or hours limit and the asset has no reading: neither expires nor warns.</summary>
		public const short NoReading = 4;
	}

	/// <summary>Where a current meter value came from.</summary>
	public static class MeterSource
	{
		public const short Gps = 1;
		public const short Manual = 2;
	}

	public static class WarrantyThresholds
	{
		public const int SoonDays = 60;
		/// <summary>5,000 miles.</summary>
		public const double SoonMeters = 8_046_720;
		/// <summary>250 hours.</summary>
		public const double SoonSeconds = 900_000;
	}

	public readonly record struct WarrantyLimits(DateOnly? ExpiryDate, double? ExpiryMeters, double? ExpiryEngineSeconds);

	public readonly record struct WarrantyMeters(double? Meters, double? EngineSeconds);

	/// <summary>A current meter value with where it came from and its date.</summary>
	public readonly record struct MeterChoice(double? Value, short? SourceId, DateOnly? Date);

	/// <summary>The pure rules of asset warranties (no database, no clock: today and the meters are arguments): status, summary, the meter choice, validation.</summary>
	public static class AssetWarrantyRules
	{
		private static readonly DateOnly MinDate = new(1900, 1, 1);
		private static readonly DateOnly MaxDate = new(2199, 12, 31);

		/// <summary>
		/// A warranty ends at whichever of its date, distance or hours limit comes first. Expired: any limit passed (date before today, meter strictly above the limit); else Expiring soon: any limit within
		/// 60 days, 5,000 mi or 250 h (the limit itself counts); else Active; No limit when none is set. A distance or hours limit with no reading neither expires nor warns. Limits are listed date, distance, hours.
		/// </summary>
		public static WarrantyEvaluationDto Evaluate(WarrantyLimits limits, WarrantyMeters meters, DateOnly today)
		{
			var list = new List<WarrantyLimitDto>();
			if (limits.ExpiryDate is { } date)
			{
				var days = date.DayNumber - today.DayNumber;
				list.Add(new WarrantyLimitDto { KindId = WarrantyLimitKind.Date, Left = days, StateId = days < 0 ? WarrantyLimitState.Expired : days <= WarrantyThresholds.SoonDays ? WarrantyLimitState.Soon : WarrantyLimitState.Ok });
			}
			if (limits.ExpiryMeters is { } meterLimit) list.Add(MeterLimit(WarrantyLimitKind.Distance, meterLimit, meters.Meters, WarrantyThresholds.SoonMeters));
			if (limits.ExpiryEngineSeconds is { } secondsLimit) list.Add(MeterLimit(WarrantyLimitKind.Hours, secondsLimit, meters.EngineSeconds, WarrantyThresholds.SoonSeconds));

			var result = new WarrantyEvaluationDto { Limits = list };
			if (list.Count == 0) { result.StatusId = WarrantyStatus.NoLimit; return result; }
			if (list.FirstOrDefault(l => l.StateId == WarrantyLimitState.Expired) is { } expired) { result.StatusId = WarrantyStatus.Expired; result.EndsByKindId = expired.KindId; return result; }
			if (list.FirstOrDefault(l => l.StateId == WarrantyLimitState.Soon) is { } soon) { result.StatusId = WarrantyStatus.ExpiringSoon; result.EndsByKindId = soon.KindId; return result; }
			result.StatusId = WarrantyStatus.Active;
			result.EndsByKindId = list.Count == 1 ? list[0].KindId : null;
			return result;
		}

		private static WarrantyLimitDto MeterLimit(short kind, double limit, double? current, double soon)
		{
			if (current is not { } c) return new WarrantyLimitDto { KindId = kind, StateId = WarrantyLimitState.NoReading };
			var left = limit - c;
			return new WarrantyLimitDto { KindId = kind, Left = left, StateId = left < 0 ? WarrantyLimitState.Expired : left <= soon ? WarrantyLimitState.Soon : WarrantyLimitState.Ok };
		}

		/// <summary>The Inventory summary of an asset, worst first as the design: none = null; any Expiring soon; else any Active or No limit (a warranty with no limit is covered) = Active; else Expired.</summary>
		public static short? Summarize(IEnumerable<short> statusIds)
		{
			var any = false;
			var active = false;
			foreach (var s in statusIds)
			{
				any = true;
				if (s == WarrantyStatus.ExpiringSoon) return WarrantyStatus.ExpiringSoon;
				if (s == WarrantyStatus.Active || s == WarrantyStatus.NoLimit) active = true;
			}
			return !any ? null : active ? WarrantyStatus.Active : WarrantyStatus.Expired;
		}

		/// <summary>
		/// The current meter: the linked device's reading when it reports one (a value of 0 is "no reading": a device with no odometer or hours source reports 0), else the asset's last manual reading, else none.
		/// Distance and hours are chosen separately.
		/// </summary>
		public static MeterChoice Choose(double? deviceValue, DateOnly? deviceDate, double? manualValue, DateOnly? manualDate)
		{
			if (deviceValue is > 0) return new MeterChoice(deviceValue, MeterSource.Gps, deviceDate);
			if (manualValue is { } m) return new MeterChoice(m, MeterSource.Manual, manualDate);
			return new MeterChoice(null, null, null);
		}

		/// <summary>Trimmed; null when empty.</summary>
		public static string? Text(string? value) => AssetRules.Text(value);

		/// <summary>All rules of a warranty list, for create and patch. Keys: <c>Warranties[i].Field</c>; a list-level problem is keyed <c>Warranties</c>.</summary>
		public static void Validate(List<ValidationResult> r, IReadOnlyList<AssetWarrantyInputDto?>? list, string field = "Warranties")
		{
			if (list == null) return;
			if (list.Count > AssetWarrantyLimits.MaxPerAsset) { r.Add(new ValidationResult($"An asset can have at most {AssetWarrantyLimits.MaxPerAsset} warranties.", [field])); return; }
			var seen = new HashSet<int>();
			for (var i = 0; i < list.Count; i++)
			{
				string K(string prop) => $"{field}[{i}].{prop}";
				var w = list[i];
				if (w == null) { r.Add(new ValidationResult("A warranty cannot be empty.", [$"{field}[{i}]"])); continue; }
				if (w.Id is { } id)
				{
					if (id < 1) r.Add(new ValidationResult("Id must be 1 or more.", [K("Id")]));
					else if (!seen.Add(id)) r.Add(new ValidationResult("The same warranty is listed twice.", [K("Id")]));
				}
				if (w.WarrantyTypeId < AssetWarrantyType.MinId || w.WarrantyTypeId > AssetWarrantyType.MaxId) r.Add(new ValidationResult("Choose a warranty type.", [K("WarrantyTypeId")]));
				if (Text(w.Provider) is { } p && p.Length > AssetWarrantyLimits.Provider) r.Add(new ValidationResult($"Provider can have at most {AssetWarrantyLimits.Provider} characters.", [K("Provider")]));
				if (Text(w.PolicyNumber) is { } n && n.Length > AssetWarrantyLimits.PolicyNumber) r.Add(new ValidationResult($"Policy / contract # can have at most {AssetWarrantyLimits.PolicyNumber} characters.", [K("PolicyNumber")]));
				if (Text(w.Notes) is { } t && t.Length > AssetWarrantyLimits.Notes) r.Add(new ValidationResult($"Coverage notes can have at most {AssetWarrantyLimits.Notes} characters.", [K("Notes")]));
				Limit(r, K("ExpiryMeters"), "Expiry distance", w.ExpiryMeters);
				Limit(r, K("ExpiryEngineSeconds"), "Expiry engine hours", w.ExpiryEngineSeconds);
				var startOk = DateOk(r, K("StartDate"), "Start date", w.StartDate);
				var expiryOk = DateOk(r, K("ExpiryDate"), "Expiry date", w.ExpiryDate);
				if (startOk && expiryOk && w.StartDate is { } s && w.ExpiryDate is { } e && s > e) r.Add(new ValidationResult("Expiry date must be on or after the start date.", [K("ExpiryDate")]));
			}
		}

		private static void Limit(List<ValidationResult> r, string key, string label, double? value)
		{
			if (value is { } v && (!double.IsFinite(v) || v <= 0 || v > AssetWarrantyLimits.MaxMeasure)) r.Add(new ValidationResult($"{label} must be a number greater than 0 and at most {AssetWarrantyLimits.MaxMeasure:0}.", [key]));
		}

		private static bool DateOk(List<ValidationResult> r, string key, string label, DateOnly? value)
		{
			if (value is { } v && (v < MinDate || v > MaxDate)) { r.Add(new ValidationResult($"{label} must be a date between 1900 and 2199.", [key])); return false; }
			return true;
		}
	}
}
