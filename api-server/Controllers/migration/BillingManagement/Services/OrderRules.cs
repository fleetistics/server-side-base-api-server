using System.ComponentModel.DataAnnotations;
using db_model.BillingManagement;
using Npgsql;

namespace api_server.BillingManagement
{
	/// <summary>The rules of the order and Quick Order bodies, the constraint mapping and the customer-request note. Pure.</summary>
	public static class OrderRules
	{
		public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		public static IEnumerable<ValidationResult> Check(OrderAccountQuery q)
		{
			foreach (var e in Text(q.Search, "Search", OrderLimits.AccountSearch)) yield return e;
			if (q.Limit < 1 || q.Limit > OrderLimits.AccountLimitMax) yield return new ValidationResult($"Limit must be between 1 and {OrderLimits.AccountLimitMax}.", ["Limit"]);
		}

		public static IEnumerable<ValidationResult> Check(OrderCancelDto d)
		{
			var reason = Normalize(d.Reason);
			if (reason == null) yield return new ValidationResult("Reason is required.", ["Reason"]);
			else foreach (var e in Text(d.Reason, "Reason", OrderLimits.CancelReason)) yield return e;
		}

		public static IEnumerable<ValidationResult> Check(OrderCreateDto d)
		{
			if (d.BuyerCompanyId <= 0) yield return new ValidationResult("BuyerCompanyId is required.", ["BuyerCompanyId"]);
			if (d.BuyerContactUserId <= 0) yield return new ValidationResult("BuyerContactUserId is required.", ["BuyerContactUserId"]);
			if (d.ShippingMethodId is <= 0) yield return new ValidationResult("ShippingMethodId must be above 0.", ["ShippingMethodId"]);
			if (d.ShippingCost is { } cost)
			{
				if (cost < 0 || cost > OrderLimits.MaxShipping) yield return new ValidationResult("ShippingCost must be between 0 and 1,000,000.00.", ["ShippingCost"]);
				else if (decimal.Round(cost, 2) != cost) yield return new ValidationResult("ShippingCost may have at most 2 decimals.", ["ShippingCost"]);
			}
			foreach (var e in Text(d.ShipToAddress, "ShipToAddress", OrderLimits.ShipToAddress)) yield return e;
			foreach (var e in Text(d.CustomerNotes, "CustomerNotes", QuoteLimits.Notes)) yield return e;

			var lines = d.Lines;
			if (lines == null || lines.Count == 0) { yield return new ValidationResult("An order needs at least one line.", ["Lines"]); yield break; }
			if (lines.Count > QuoteLimits.MaxLines) { yield return new ValidationResult($"An order may have at most {QuoteLimits.MaxLines} lines.", ["Lines"]); yield break; }
			for (var i = 0; i < lines.Count; i++)
			{
				var l = lines[i];
				if (l == null) { yield return new ValidationResult("A line must not be null.", [$"Lines[{i}]"]); continue; }
				if (l.ProductId <= 0) yield return new ValidationResult("ProductId is required.", [$"Lines[{i}].ProductId"]);
				if (l.Quantity < 1 || l.Quantity > QuoteLimits.MaxQuantity) yield return new ValidationResult("Quantity must be a whole number from 1 to 1,000,000.", [$"Lines[{i}].Quantity"]);
				if (l.PricingUnitId is <= 0) yield return new ValidationResult("PricingUnitId must be above 0.", [$"Lines[{i}].PricingUnitId"]);
				if (l.UnitPrice is { } price)
				{
					if (price < 0 || price > QuoteLimits.MaxPrice) yield return new ValidationResult("UnitPrice must be between 0 and 1,000,000.00.", [$"Lines[{i}].UnitPrice"]);
					else if (decimal.Round(price, 2) != price) yield return new ValidationResult("UnitPrice may have at most 2 decimals.", [$"Lines[{i}].UnitPrice"]);
				}
			}
		}

		public static IEnumerable<ValidationResult> Check(QuickOrderCreateDto d)
		{
			if (d.SellerCompanyId is <= 0) yield return new ValidationResult("SellerCompanyId must be above 0.", ["SellerCompanyId"]);
			if (d.ProductId <= 0) yield return new ValidationResult("ProductId is required.", ["ProductId"]);
			if (d.Quantity < 1 || d.Quantity > QuoteLimits.MaxQuantity) yield return new ValidationResult("Quantity must be a whole number from 1 to 1,000,000.", ["Quantity"]);
			if (d.PricingUnitId is <= 0) yield return new ValidationResult("PricingUnitId must be above 0.", ["PricingUnitId"]);
			if (Normalize(d.Location) == null) yield return new ValidationResult("Location is required.", ["Location"]);
			else foreach (var e in Text(d.Location, "Location", OrderLimits.QuickLocation)) yield return e;
			foreach (var e in Text(d.ContactCompany, "ContactCompany", OrderLimits.QuickCompany)) yield return e;
			var name = Normalize(d.ContactName);
			if (name == null) yield return new ValidationResult("ContactName is required.", ["ContactName"]);
			else foreach (var e in Text(d.ContactName, "ContactName", OrderLimits.QuickContactName)) yield return e;
			var email = Normalize(d.ContactEmail);
			if (email == null) yield return new ValidationResult("ContactEmail is required.", ["ContactEmail"]);
			else if (d.ContactEmail!.Length > OrderLimits.QuickEmail + QuoteLimits.RawSlack || email.Length > OrderLimits.QuickEmail) yield return new ValidationResult($"ContactEmail must be at most {OrderLimits.QuickEmail} characters.", ["ContactEmail"]);
			else if (!EmailOk(email)) yield return new ValidationResult("ContactEmail must be an email address.", ["ContactEmail"]);
			foreach (var e in Text(d.ContactPhone, "ContactPhone", OrderLimits.QuickPhone)) yield return e;
			foreach (var e in Text(d.Notes, "Notes", OrderLimits.QuickNotes)) yield return e;
		}

		/// <summary>Exactly one '@' with text on both sides, and no white space.</summary>
		public static bool EmailOk(string email)
		{
			var at = email.IndexOf('@');
			return at > 0 && at < email.Length - 1 && email.IndexOf('@', at + 1) < 0 && !email.Any(char.IsWhiteSpace);
		}

		/// <summary>The customer note of a Quick Order draft: "Customer request", the contact, then the location and notes when given, one per line.</summary>
		public static string CustomerRequestNote(string contactName, string contactEmail, string? phone, string? company, string? location, string? notes)
		{
			// A request from Connections may come without an email or a phone number.
			var contact = string.Join(", ", new[] { contactName, contactEmail, phone }.Where(part => !string.IsNullOrEmpty(part)));
			var lines = new List<string> { "Customer request", $"Contact: {contact}" };
			// The longest note (all fields at their limits) stays under QuoteLimits.Notes.
			if (company != null) lines.Add($"Company: {company}");
			if (location != null) lines.Add($"Location: {location}");
			if (notes != null) lines.Add($"Notes: {notes}");
			return string.Join('\n', lines);
		}

		/// <summary>The unique index on the source quote decides a double convert.</summary>
		public static QuoteOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_bill_document_source_quote") => QuoteOutcome.QuoteStatusChanged,
			_ => null,
		};

		/// <summary>Optional text: UTF-16 length after trimming; the raw input is capped at limit + slack so a huge body is refused before it is trimmed.</summary>
		private static IEnumerable<ValidationResult> Text(string? raw, string field, int limit)
		{
			if (raw == null) yield break;
			if (raw.Length > limit + QuoteLimits.RawSlack || raw.Trim().Length > limit) yield return new ValidationResult($"{field} must be at most {limit} characters.", [field]);
		}
	}
}
