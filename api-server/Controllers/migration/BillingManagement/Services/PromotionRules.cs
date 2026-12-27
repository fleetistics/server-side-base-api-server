using System.Globalization;
using System.Text.RegularExpressions;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	public enum PromotionState : short
	{
		Active = 1,
		NotStarted = 2,
		Ended = 3,
		Off = 4,
	}

	/// <summary>The rules of promotion codes and credits, the design's <c>fltPromoCheck</c> and <c>fltPromoFor</c>. Pure.</summary>
	public static partial class PromotionRules
	{
		[GeneratedRegex(@"^[A-Z0-9-]{3,20}\z")]
		private static partial Regex CodePattern();

		public static string NormalizeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();

		/// <summary>The field errors of a code; its sections and whether the code is free are checked by the caller.</summary>
		public static Dictionary<string, string[]> Check(PromotionCodeWriteDto d)
		{
			var errors = new Dictionary<string, string[]>();
			if (!CodePattern().IsMatch(NormalizeCode(d.Code))) errors["Code"] = ["Use 3 to 20 letters, numbers or dashes for the code."];
			if (d.KindId is not (PromotionKind.Percent or PromotionKind.Amount)) errors["KindId"] = ["Pick the kind of discount."];
			if (d.Value is not { } value || value <= 0) errors["Value"] = ["Enter the discount."];
			else if (decimal.Round(value, 2) != value) errors["Value"] = ["At most 2 decimals."];
			else if (d.KindId == PromotionKind.Percent && value > 100) errors["Value"] = ["A percentage is at most 100."];
			else if (value > DiscountLimits.MaxAmount) errors["Value"] = [$"At most {DiscountLimits.MaxAmount.ToString("N0", CultureInfo.InvariantCulture)}."];
			if (d.AppliesToId is not (PromotionAppliesTo.OneTime or PromotionAppliesTo.Monthly or PromotionAppliesTo.Everything)) errors["AppliesToId"] = ["Pick what it applies to."];
			if (d.StartDate == null) errors["StartDate"] = ["Enter the first day."];
			if (d.EndDate == null || d.EndDate < d.StartDate) errors["EndDate"] = ["The last day has to be on or after the first day."];
			if (d.MaxUses is { } max && (max <= 0 || max > int.MaxValue || decimal.Truncate(max) != max)) errors["MaxUses"] = ["The limit has to be a whole number."];
			if (d.Note?.Trim().Length > DiscountLimits.Note) errors["Note"] = [$"At most {DiscountLimits.Note} characters."];
			if (d.SectionIds is { } ids && ids.Distinct().Count() != ids.Count) errors["SectionIds"] = ["A section is named twice."];
			return errors;
		}

		/// <summary>An amount of money above 0 with at most 2 decimals, or why not.</summary>
		public static string? CheckAmount(decimal? amount) =>
			amount is not { } value || value <= 0 ? "Enter an amount above 0."
			: decimal.Round(value, 2) != value ? "At most 2 decimals."
			: value > DiscountLimits.MaxAmount ? $"At most {DiscountLimits.MaxAmount.ToString("N0", CultureInfo.InvariantCulture)}." : null;

		public static string? CheckReason(string? reason) =>
			string.IsNullOrWhiteSpace(reason) ? "Enter a reason."
			: reason.Trim().Length > DiscountLimits.Reason ? $"At most {DiscountLimits.Reason} characters." : null;

		/// <summary>The first and last day are included.</summary>
		public static PromotionState State(bool isActive, DateOnly start, DateOnly end, DateOnly today) =>
			!isActive ? PromotionState.Off : today < start ? PromotionState.NotStarted : today > end ? PromotionState.Ended : PromotionState.Active;

		/// <summary>Why the code may not be put on a quote, in the design's order; null when it may. <paramref name="stored"/> is null when the seller has no such code.</summary>
		public static string? Refusal(string code, BillingPromotionCode? stored, DateOnly today, int uses, int accountUses)
		{
			if (code.Length == 0) return "Enter a promotion code.";
			if (stored is not { IsActive: true }) return $"{code} is not a promotion code in use.";
			if (today < stored.StartDate) return $"{code} starts on {Day(stored.StartDate)}.";
			if (today > stored.EndDate) return $"{code} ended on {Day(stored.EndDate)}.";
			if (stored.MaxUses is { } max && uses >= max) return $"{code} has been used {max} times, its limit.";
			return stored.OncePerAccount && accountUses > 0 ? $"This account already used {code}." : null;
		}

		/// <summary>What is left of a credit; never below 0, and nothing of a voided one.</summary>
		public static decimal CreditLeft(decimal amount, bool voided, decimal taken) => voided ? 0 : Math.Max(0, amount - taken);

		public static string CreditNumber(int number) => "CR-" + number.ToString("D4", CultureInfo.InvariantCulture);

		/// <summary>A day as the portal shows it.</summary>
		private static string Day(DateOnly day) => day.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US"));
	}
}
