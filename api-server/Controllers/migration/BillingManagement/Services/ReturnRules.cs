using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The return policy and what follows from a return's fields. Plain rules: no database.</summary>
	public static class ReturnRules
	{
		/// <summary>Unused devices: days after delivery.</summary>
		public const int UnusedDays = 10;
		/// <summary>The restocking fee of an unused device, in percent.</summary>
		public const decimal RestockPercent = 20m;
		/// <summary>Wrong, damaged or missing on arrival: days after delivery.</summary>
		public const int ArrivalDays = 5;
		public const int WarrantyMonths = 12;
		/// <summary>Days to send an approved return back.</summary>
		public const int SendDays = 10;
		public const int FirstNumber = 1001;
		public const int ReasonMin = 3;
		public const string InstalledText = "The devices were installed; only unused ones can be sent back.";

		public static readonly short[] Kinds = [ReturnKind.Unused, ReturnKind.Arrival, ReturnKind.Warranty];

		public static string Number(int number) => $"RMA-{number}";

		public static DateOnly LastDay(short kind, DateOnly delivered) =>
			kind == ReturnKind.Warranty ? delivered.AddMonths(WarrantyMonths) : delivered.AddDays(kind == ReturnKind.Arrival ? ArrivalDays : UnusedDays);

		public static short FirstResolution(short kind) =>
			kind == ReturnKind.Unused ? ReturnResolution.Money : kind == ReturnKind.Warranty ? ReturnResolution.Replacement : ReturnResolution.Undecided;

		public static string KindText(short kind) => kind == ReturnKind.Unused ? "Send back unused" : kind == ReturnKind.Arrival ? "Wrong, damaged or missing on arrival" : "Stopped working (warranty)";

		/// <summary>Its units count against what was delivered: an open return, and one that ended in money. Replaced units can come back again.</summary>
		public static bool HoldsUnits(BillingReturn r) =>
			IsOpen(r.StatusId) || (r.StatusId == ReturnStatus.Closed && r.ResolutionId == ReturnResolution.Money);

		public static bool IsOpen(short status) => status is ReturnStatus.Requested or ReturnStatus.Approved or ReturnStatus.Received;

		/// <summary>The share of a line's price that <paramref name="units"/> of it make, after the document's discount.</summary>
		public static decimal Net(decimal units, decimal unitPrice, decimal discountPercent) => DocumentRules.Round2(DocumentRules.Round2(units * unitPrice) * (100m - discountPercent) / 100m);

		public static decimal Fee(decimal net, decimal percent) => DocumentRules.Round2(net * percent / 100m);

		/// <summary>What the seller can do next.</summary>
		public static List<string> SellerActions(BillingReturn r)
		{
			if (r.StatusId == ReturnStatus.Requested) return ["approve", "refuse", "withdraw"];
			var replaced = r.ReplacementShippedDate != null;
			var ship = r.ResolutionId == ReturnResolution.Replacement && !replaced && (r.StatusId == ReturnStatus.Received || (r.StatusId == ReturnStatus.Approved && r.ReplacementFirst));
			var actions = new List<string>();
			if (r.StatusId == ReturnStatus.Approved)
			{
				actions.AddRange(["receive", "tracking"]);
				if (!replaced) actions.Add("withdraw");
			}
			if (r.StatusId == ReturnStatus.Received)
			{
				if (r.ResolutionId == ReturnResolution.Money) actions.Add("settle");
				if (!replaced) actions.Add("reject");
			}
			if (ship) actions.Add("replacement");
			return actions;
		}

		public static List<string> BuyerActions(BillingReturn r)
		{
			var actions = new List<string>();
			if (r.StatusId == ReturnStatus.Approved) actions.Add("tracking");
			if (r.StatusId is ReturnStatus.Requested or ReturnStatus.Approved && r.ReplacementShippedDate == null) actions.Add("withdraw");
			return actions;
		}

		public static bool IsLate(BillingReturn r, DateOnly today) => r.StatusId == ReturnStatus.Approved && r.SendBy is { } last && today > last;

		public static string State(BillingReturn r, DateOnly today) => r.StatusId switch
		{
			ReturnStatus.Requested => "Requested",
			ReturnStatus.Approved => IsLate(r, today) ? "Not received in time" : r.TrackingNumber != null ? "On its way back" : r.ReplacementShippedDate != null ? "Replacement sent, waiting for the return" : "Approved",
			ReturnStatus.Received => "Received",
			ReturnStatus.Closed => r.ResolutionId != ReturnResolution.Money ? "Closed, replaced" : r.RefundAmount > 0 ? "Closed, refund recorded" : r.CreditedAmount > 0 ? "Closed, credited" : r.TakenOffAmount > 0 ? "Closed, invoice lowered" : "Closed",
			ReturnStatus.Refused => "Refused",
			ReturnStatus.Withdrawn => "Withdrawn",
			_ => "Not accepted",
		};

		public sealed record Split(decimal Value, decimal Fee, decimal TakenOff, decimal WrittenOff, decimal Credit, decimal Refund, decimal MaxRefund);

		/// <summary>
		/// Where the money of a return goes. First it lowers the open balance, then it uses up what was written off. The rest goes back, at most what was paid and not yet given back; what was paid with account credit returns as
		/// account credit; a refund is at most the money received less the refunds already recorded.
		/// </summary>
		/// <param name="value">Goods and their tax, before the fee.</param>
		/// <param name="left">What was charged for the line and not yet given back by other returns.</param>
		/// <param name="writtenOff">The written-off amount that earlier returns have not used up.</param>
		public static Split Money(decimal value, decimal fee, decimal left, decimal balance, decimal writtenOff, decimal moneyPaid, decimal creditPaid, decimal credited, decimal refunded, bool asRefund)
		{
			var due = Math.Min(Math.Max(0m, value - fee), Math.Max(0m, left));
			var takenOff = Math.Min(due, Math.Max(0m, balance));
			var covered = Math.Min(due - takenOff, Math.Max(0m, writtenOff));
			var rest = Math.Min(due - takenOff - covered, Math.Max(0m, moneyPaid + creditPaid - credited - refunded));
			var asCredit = Math.Min(rest, Math.Max(0m, creditPaid - credited));
			var maxRefund = Math.Min(rest - asCredit, Math.Max(0m, moneyPaid - refunded));
			var refund = asRefund ? maxRefund : 0m;
			return new Split(value, fee, takenOff, covered, rest - refund, refund, maxRefund);
		}
	}
}
