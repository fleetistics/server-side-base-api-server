using System.Globalization;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The rules of Quotes &amp; Orders: line prices, totals, the plan warning, billing starts and the list of changes of a revision. Pure.</summary>
	public static class SalesRules
	{
		public const string InstallationSku = "SVC-INSTALL";

		/// <summary>A promotion code as far as a price needs it.</summary>
		public sealed record Code(string Name, short KindId, decimal Value, short AppliesToId, IReadOnlySet<int> SectionIds);

		public readonly record struct LinePrice(decimal UnitPrice, decimal ListPrice, int? TierFromQty, short Reduction);

		/// <summary>
		/// The design's <c>fltPriceLines</c> for one line: the volume price of all units of the product on the quote, then the code, or without a code the account's discount on a one-time price.
		/// A price typed by hand stays. <paramref name="listPrice"/> is the product's own price.
		/// </summary>
		public static LinePrice Price(decimal listPrice, IReadOnlyCollection<DocumentRules.TierInfo> tiers, int units, bool recurring, int? sectionId, decimal? manualPrice, Code? code, decimal accountDiscount)
		{
			if (manualPrice is { } manual) return new(manual, manual, null, SalesReduction.None);
			var price = DocumentRules.TierPrice(listPrice, tiers, units, null);
			var from = price == listPrice || tiers.Count == 0 ? null
				: tiers.Where(t => t.PricingUnitId == tiers.Min(x => x.PricingUnitId) && t.FromQty <= units && (t.ToQty == null || units <= t.ToQty)).Select(t => (int?)t.FromQty).Max();
			if (from < 2) from = null;
			if (code != null)
			{
				if (price <= 0 || !Hits(code, recurring, sectionId)) return new(price, price, from, SalesReduction.None);
				var off = code.KindId == PromotionKind.Percent ? price * (1 - code.Value / 100m) : price - code.Value;
				return new(Math.Max(0, DocumentRules.Round2(off)), price, from, SalesReduction.Code);
			}
			if (accountDiscount <= 0 || recurring || price <= 0) return new(price, price, from, SalesReduction.None);
			return new(Math.Max(0, DocumentRules.Round2(price * (1 - accountDiscount / 100m))), price, from, SalesReduction.AccountDiscount);
		}

		public static bool Hits(Code code, bool recurring, int? sectionId) =>
			(code.AppliesToId == PromotionAppliesTo.Everything || (code.AppliesToId == PromotionAppliesTo.Monthly) == recurring)
			&& (code.SectionIds.Count == 0 || (sectionId is { } id && code.SectionIds.Contains(id)));

		public readonly record struct MoneyLine(decimal Amount, bool IsRecurring, bool Taxable, string Unit);

		/// <summary>The design's <c>fltCalc</c>: tax on the taxable one-time lines only. <see cref="DocumentRules.DocumentTotals.Total"/> is before account credit.</summary>
		public static DocumentRules.DocumentTotals Totals(IReadOnlyCollection<MoneyLine> lines, decimal ratePercent)
		{
			var subtotal = lines.Where(l => !l.IsRecurring).Sum(l => l.Amount);
			var tax = DocumentRules.TaxOf(lines.Where(l => !l.IsRecurring && l.Taxable).Sum(l => l.Amount), ratePercent);
			return new(subtotal, 0m, tax, subtotal + tax, lines.Where(l => l.IsRecurring).Sum(l => DocumentRules.MonthlyOf(l.Amount, l.Unit)));
		}

		public readonly record struct PlanLine(int ProductId, string Name, int Quantity, int? RequiredProductId, bool IsHardware);

		/// <summary>One text per required plan whose quantity differs from its devices'. <paramref name="planNames"/> names a plan that is not on the quote.</summary>
		public static List<string> PlanWarnings(IReadOnlyCollection<PlanLine> lines, IReadOnlyDictionary<int, string> planNames) =>
			lines.Where(l => l.IsHardware && l.RequiredProductId != null).GroupBy(l => l.RequiredProductId!.Value).Select(g =>
			{
				var need = g.Sum(l => l.Quantity);
				var have = lines.Where(l => l.ProductId == g.Key).Sum(l => l.Quantity);
				if (need == have) return null;
				var name = lines.FirstOrDefault(l => l.ProductId == g.Key).Name ?? planNames.GetValueOrDefault(g.Key) ?? "required";
				if (!name.EndsWith(" plan", StringComparison.OrdinalIgnoreCase)) name += " plan";
				return $"{need} {(need == 1 ? "device needs" : "devices need")} the {name}, but the quote has {have}.";
			}).Where(t => t != null).Select(t => t!).ToList();

		/// <summary>A line of a sales order as far as billing starts need it.</summary>
		public readonly record struct OrderLine(int ProductId, string Sku, bool IsRecurring, bool IsHardware, int? RequiredProductId, DateOnly? DeliveredDate, DateOnly? DoneDate);

		/// <summary>
		/// The design's <c>fltLineStart</c>: days after the last delivery of the plan's devices (else of all devices), or the installation day or the day staff enabled if sooner.
		/// Without devices the signing day counts. Null while nothing has decided it.
		/// </summary>
		public static DateOnly? BillingStart(IReadOnlyCollection<OrderLine> lines, int planProductId, int startDays, DateOnly signedDay, DateOnly? enabledDate)
		{
			var hardware = lines.Where(l => l.IsHardware).ToList();
			var mine = hardware.Where(l => l.RequiredProductId == planProductId).ToList();
			var devices = mine.Count > 0 ? mine : hardware;
			DateOnly? last = devices.Count == 0 ? signedDay : devices.All(d => d.DeliveredDate != null) ? devices.Max(d => d.DeliveredDate) : null;
			var installed = devices.Count == 0 ? null : lines.Where(l => l.Sku == InstallationSku && l.DoneDate != null).Min(l => l.DoneDate);
			return new[] { last?.AddDays(startDays), installed, enabledDate }.Where(d => d != null).Min();
		}

		/// <summary>The first month billed in full: the start's own when it is the 1st, else the next.</summary>
		public static DateOnly FirstFullMonth(DateOnly start) => start.Day == 1 ? start : DocumentRules.FirstOfMonth(start).AddMonths(1);

		public static string Money(decimal value) => (value < 0 ? "-$" : "$") + Math.Abs(value).ToString("0.00", CultureInfo.InvariantCulture);

		/// <summary>The design's <c>fltRevisionChanges</c>, without payment methods and the tax checkbox. Lines are matched by product, in order.</summary>
		public static List<string> Changes(SalesSnapshot before, SalesSnapshot after)
		{
			var changes = new List<string>();
			var rest = before.Lines.ToList();
			foreach (var line in after.Lines)
			{
				var old = rest.FirstOrDefault(l => l.ProductId == line.ProductId);
				if (old == null)
				{
					changes.Add($"Added {line.Quantity} × {line.Name} at {Money(line.UnitPrice)}{(line.IsRecurring ? " a month each" : " each")}");
					continue;
				}
				rest.Remove(old);
				if (old.Quantity != line.Quantity) changes.Add($"{line.Name}: quantity {old.Quantity} → {line.Quantity}");
				if (old.UnitPrice != line.UnitPrice) changes.Add($"{line.Name}: price {Money(old.UnitPrice)} → {Money(line.UnitPrice)}");
				if ((old.PartNumber ?? old.Sku) != (line.PartNumber ?? line.Sku)) changes.Add($"{line.Name}: product code {old.PartNumber ?? old.Sku} → {line.PartNumber ?? line.Sku}");
				if (line.IsRecurring && old.StartDays != line.StartDays) changes.Add($"{line.Name}: billing starts {old.StartDays} → {line.StartDays} days after delivery");
				if (old.DeliveryId != line.DeliveryId) changes.Add($"{line.Name}: ships from {Ships(old.DeliveryId, after.SellerName)} → {Ships(line.DeliveryId, after.SellerName)}");
			}
			changes.AddRange(rest.Select(l => $"Removed {l.Quantity} × {l.Name}"));
			if (before.ContactName != after.ContactName) changes.Add($"Contact {before.ContactName} → {after.ContactName}");
			if (before.PaymentTerm != after.PaymentTerm) changes.Add($"Payment terms {before.PaymentTerm} → {after.PaymentTerm}");
			if ((before.TaxRate == 0) != (after.TaxRate == 0)) changes.Add(after.TaxRate == 0 ? "Sales tax removed" : "Sales tax added");
			else if (before.TaxRate != after.TaxRate) changes.Add($"Sales tax rate {before.TaxRate:0.###}% → {after.TaxRate:0.###}%");
			if (before.TermsVersionId != after.TermsVersionId) changes.Add($"Terms of Sale: version {after.TermsVersion}");
			if (before.PromotionCode != after.PromotionCode) changes.Add(after.PromotionCode != null ? $"Promotion code {after.PromotionCode}" : $"Promotion code {before.PromotionCode} removed");
			if (before.Credit != after.Credit) changes.Add($"Account credit {Money(before.Credit)} → {Money(after.Credit)}");
			if (before.AccessFeeNote != after.AccessFeeNote) changes.Add(after.AccessFeeNote ?? "Application access fee removed");
			if (before.ShipToAddress != after.ShipToAddress) changes.Add("Delivery address updated");
			if (before.ExpiryDate != after.ExpiryDate) changes.Add($"Expires {Day(before.ExpiryDate)} → {Day(after.ExpiryDate)}");
			if (before.CustomerNotes != after.CustomerNotes) changes.Add($"Notes from {after.SellerName} updated");
			return changes;
		}

		private static string Ships(short? deliveryId, string seller) => deliveryId == CatalogDelivery.Supplier ? "the supplier" : $"{seller} stock";

		public static string Day(DateOnly day) => day.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US"));
	}
}
