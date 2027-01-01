using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The rules of a payment's details, one for all invoices. No message repeats what was typed.</summary>
	public static class PaymentDetails
	{
		private const string NotForMethod = "This payment method does not record this.";

		/// <summary>The trimmed details of the method, with the refused fields added to <paramref name="errors"/> under <c>Details.&lt;Field&gt;</c>; null when there is nothing to keep.</summary>
		public static PaymentDetailsDto? Check(short methodId, PaymentDetailsDto? typed, DateOnly today, Dictionary<string, string[]> errors)
		{
			void Bad(string field, string message) => errors.TryAdd($"Details.{field}", [message]);
			var d = new PaymentDetailsDto
			{
				CardBrand = InvoiceRules.Normalize(typed?.CardBrand), Last4 = InvoiceRules.Normalize(typed?.Last4), AuthorizationCode = InvoiceRules.Normalize(typed?.AuthorizationCode),
				TraceNumber = InvoiceRules.Normalize(typed?.TraceNumber), BankName = InvoiceRules.Normalize(typed?.BankName), CheckNumber = InvoiceRules.Normalize(typed?.CheckNumber),
				CheckDate = typed?.CheckDate, ReceiptNumber = InvoiceRules.Normalize(typed?.ReceiptNumber),
			};
			var card = methodId == BillingPaymentMethod.Card;
			var ach = methodId == BillingPaymentMethod.Ach;
			var check = methodId == BillingPaymentMethod.Check;
			var wire = methodId == BillingPaymentMethod.Wire;

			void Text(string field, string? value, int length, bool belongs)
			{
				if (value == null) return;
				if (!belongs) Bad(field, NotForMethod);
				else if (CardNumberRule.HoldsFullCard(value)) Bad(field, CardNumberRule.FullCardMessage);
				else if (value.Length > length) Bad(field, $"At most {length} characters.");
			}
			Text("CardBrand", d.CardBrand, 30, card);
			Text("AuthorizationCode", d.AuthorizationCode, 40, card);
			Text("TraceNumber", d.TraceNumber, 60, ach || wire);
			Text("BankName", d.BankName, 100, ach || check);
			Text("ReceiptNumber", d.ReceiptNumber, 40, methodId == BillingPaymentMethod.Cash);

			if (d.Last4 != null && !card) Bad("Last4", NotForMethod);
			else if (card && (d.Last4 == null || d.Last4.Length != 4 || !d.Last4.All(char.IsAsciiDigit))) Bad("Last4", "Enter the last 4 digits of the card.");
			if ((ach || wire) && d.TraceNumber == null) Bad("TraceNumber", ach ? "Enter the ACH trace or confirmation number." : "Enter the wire confirmation number.");
			if (d.CheckNumber != null && !check) Bad("CheckNumber", NotForMethod);
			else if (check && (d.CheckNumber == null || d.CheckNumber.Length > 12 || !d.CheckNumber.All(char.IsAsciiDigit))) Bad("CheckNumber", "Enter the check number, 1 to 12 digits.");
			if (d.CheckDate != null && !check) Bad("CheckDate", NotForMethod);
			else if (check && d.CheckDate == null) Bad("CheckDate", "Enter the date on the check.");
			else if (d.CheckDate is { } date && (date > today || date.Year < 2000)) Bad("CheckDate", "Not after today, and not before 2000.");

			var empty = d is { CardBrand: null, Last4: null, AuthorizationCode: null, TraceNumber: null, BankName: null, CheckNumber: null, CheckDate: null, ReceiptNumber: null };
			return empty ? null : d;
		}

		/// <summary>The reference lists show, from checked details; null keeps the typed one.</summary>
		public static string? Reference(short methodId, PaymentDetailsDto? d)
		{
			if (d == null) return null;
			var bank = d.BankName == null ? "" : $" · {d.BankName}";
			var text = methodId switch
			{
				BillingPaymentMethod.Card => $"{d.CardBrand ?? "Card"} •••• {d.Last4}" + (d.AuthorizationCode == null ? "" : $" · auth {d.AuthorizationCode}"),
				BillingPaymentMethod.Ach => $"ACH {d.TraceNumber}{bank}",
				BillingPaymentMethod.Check => $"Check #{d.CheckNumber}{bank}",
				BillingPaymentMethod.Wire => $"Wire {d.TraceNumber}",
				BillingPaymentMethod.Cash => $"Receipt {d.ReceiptNumber}",
				_ => null,
			};
			return text?.Length > InvoiceLimits.PaymentReference ? text[..InvoiceLimits.PaymentReference] : text;
		}

		public static BillingPaymentDetail Row(int paymentId, PaymentDetailsDto d) => new()
		{
			PaymentId = paymentId, CardBrand = d.CardBrand, Last4 = d.Last4, AuthorizationCode = d.AuthorizationCode, TraceNumber = d.TraceNumber, BankName = d.BankName, CheckNumber = d.CheckNumber,
			CheckDate = d.CheckDate, ReceiptNumber = d.ReceiptNumber,
		};

		public static PaymentDetailsDto Of(BillingPaymentDetail d) => new()
		{
			CardBrand = d.CardBrand, Last4 = d.Last4, AuthorizationCode = d.AuthorizationCode, TraceNumber = d.TraceNumber, BankName = d.BankName, CheckNumber = d.CheckNumber, CheckDate = d.CheckDate,
			ReceiptNumber = d.ReceiptNumber,
		};
	}
}
