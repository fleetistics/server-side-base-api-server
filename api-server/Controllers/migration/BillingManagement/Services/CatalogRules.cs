using System.Text;
using db_model.BillingManagement;

namespace api_server.BillingManagement
{
	/// <summary>The rules of a catalog item. Pure. The portal shows the same checks while typing.</summary>
	public static class CatalogRules
	{
		public const string NoPriceYet = "This item has no price yet.";

		public static bool IsSubscription(short categoryId) => categoryId is ProductCategory.Subscription or ProductCategory.Support;

		/// <summary>The categories a new item of this page may take.</summary>
		public static bool IsNewCategory(short categoryId) => categoryId is ProductCategory.Subscription or ProductCategory.Hardware or ProductCategory.Service or ProductCategory.Fee;

		public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		/// <summary>The errors of the form for an item of this category, keyed by property (volume rows as <c>VolumePrices[i].Field</c>). The section, vendor and required plan are checked against the database by the service.</summary>
		public static Dictionary<string, string[]> Check(CatalogItemWriteDto d, short categoryId, bool volumeRows)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string key, string message) => errors.TryAdd(key, [message]);
			void Length(string? value, int limit, string key) { if (value?.Trim().Length > limit) Bad(key, $"At most {limit} characters."); }
			void Money(decimal value, string key)
			{
				if (value < 0 || value > ProductLimits.MaxPrice) Bad(key, "From 0 to 1,000,000.00.");
				else if (decimal.Round(value, 2) != value) Bad(key, "At most 2 decimals.");
			}

			if (Clean(d.Name) == null) Bad("Name", "Enter the product or service name.");
			Length(d.Name, ProductLimits.Name, "Name");
			Length(d.Description, ProductLimits.Description, "Description");
			var unit = Clean(d.Unit);
			if (unit == null) Bad("Unit", "Enter a unit (each, /device/mo …).");
			Length(d.Unit, ProductLimits.Unit, "Unit");
			// The unit alone makes a line monthly, so a one-time item must not carry such a unit.
			if (unit != null && !IsSubscription(categoryId) && DocumentRules.IsRecurringLine(false, unit)) Bad("Unit", "A unit ending in /mo or /yr is billed monthly: use it for a subscription only.");
			Length(d.Group, CatalogLimits.Group, "Group");
			Length(d.PartNumber, CatalogLimits.PartNumber, "PartNumber");
			Length(d.SupplierPartNumber, CatalogLimits.PartNumber, "SupplierPartNumber");
			if (d.SectionId == null) Bad("SectionId", "Pick a section.");
			if (!d.PriceNotSet)
			{
				if (d.Price is not { } price) Bad("Price", "Enter the price, or turn on Price not set yet.");
				else Money(price, "Price");
			}
			if (d.Cost is { } cost) Money(cost, "Cost");
			if (IsSubscription(categoryId))
			{
				if (d.StartDays is not { } days || days < 0 || days > CatalogLimits.MaxStartDays) Bad("StartDays", "Starts billing after must be 0–90 days.");
				if (d.AgreementMonths is { } months && (months < 1 || months > CatalogLimits.MaxAgreementMonths)) Bad("AgreementMonths", "An agreement is 1 to 120 months.");
			}
			if (categoryId == ProductCategory.Hardware)
			{
				if (d.DeliveryId is not (CatalogDelivery.OwnStock or CatalogDelivery.Supplier)) Bad("DeliveryId", "Choose how it is delivered.");
				else if (d.DeliveryId == CatalogDelivery.Supplier && d.VendorCompanyId == null) Bad("VendorCompanyId", "Name the supplier that delivers this item.");
			}
			if (volumeRows && d.VolumePrices is { Count: > 0 } rows) CheckVolume(rows, d, Bad);
			return errors;
		}

		private static void CheckVolume(List<CatalogVolumePriceDto> rows, CatalogItemWriteDto d, Action<string, string> bad)
		{
			if (d.PriceNotSet) { bad("VolumePrices", "Volume prices need a price."); return; }
			if (rows.Count > ProductLimits.MaxTiers) { bad("VolumePrices", $"At most {ProductLimits.MaxTiers} volume rows."); return; }
			if (rows.Any(r => r == null)) { bad("VolumePrices", "A volume row must not be empty."); return; }
			if (rows.Any(r => r.FromQty < 2 || r.FromQty > ProductLimits.MaxQty)) bad("VolumePrices", "A volume price starts at a whole number of 2 or more units.");
			else if (rows.Any(r => r.Price < 0 || decimal.Round(r.Price, 2) != r.Price)) bad("VolumePrices", "Enter a price of 0 or more, with at most 2 decimals, for each volume row.");
			else if (rows.Select(r => r.FromQty).Distinct().Count() != rows.Count) bad("VolumePrices", "Two volume rows start at the same quantity.");
			else
			{
				var last = d.Price ?? 0m;
				foreach (var row in rows.OrderBy(r => r.FromQty))
				{
					if (row.Price >= last) { bad("VolumePrices", "Each volume price has to be lower than the one before it."); return; }
					last = row.Price;
				}
			}
		}

		/// <summary>The volume rows as the tiers hold them, or null when the tiers have another shape (another unit, a gap, a start below 2, a closed end, a price that is not lower).</summary>
		public static List<CatalogVolumePriceDto>? VolumeRows(decimal price, IReadOnlyCollection<PriceTier> tiers)
		{
			var sorted = tiers.OrderBy(t => t.FromQty).ToList();
			var last = price;
			for (var i = 0; i < sorted.Count; i++)
			{
				var t = sorted[i];
				var end = i + 1 < sorted.Count ? sorted[i + 1].FromQty - 1 : (int?)null;
				if (t.PricingUnitId != PricingUnit.Items || t.FromQty < 2 || t.ToQty != end || t.RetailPrice >= last) return null;
				last = t.RetailPrice;
			}
			return sorted.Select(t => new CatalogVolumePriceDto { FromQty = t.FromQty, Price = t.RetailPrice }).ToList();
		}

		/// <summary>The design's warnings: they save, but flag the item "To check". <paramref name="samePartNames"/>: the other items with this part number.</summary>
		public static List<string> Warnings(CatalogItemWriteDto d, short categoryId, IReadOnlyList<string> samePartNames, bool sameName)
		{
			var warnings = new List<string>();
			var part = Clean(d.PartNumber);
			if (d.PriceNotSet) warnings.Add("No price yet");
			else if (d.Price == 0) warnings.Add("Price is $0 — free, or not set yet?");
			if (part == null && (IsSubscription(categoryId) || categoryId == ProductCategory.Hardware)) warnings.Add("No part #");
			if (part != null && (part.Contains('?') || part.Contains('@'))) warnings.Add("Part # has a \"?\" or \"@\" — confirm it");
			if (samePartNames.Count > 0) warnings.Add($"Part # {part} is also used by {string.Join(", ", samePartNames)}");
			if (sameName) warnings.Add($"Another item in this section is called {Clean(d.Name)}");
			if (!d.PriceNotSet && d.Price > 0 && d.Cost > d.Price) warnings.Add("Cost is higher than the price");
			return warnings;
		}

		public static string? Note(List<string> warnings)
		{
			if (warnings.Count == 0) return null;
			var note = string.Join("; ", warnings);
			return note.Length <= CatalogLimits.CheckNote ? note : note[..(CatalogLimits.CheckNote - 1)] + "…";
		}

		/// <summary>The SKU of a new item: the part number in capitals (spaces as "-", other forbidden characters left out), else three characters of the section's name and a number; "-2", "-3" when taken.</summary>
		public static string Sku(string? partNumber, string sectionName, ISet<string> taken)
		{
			var text = new StringBuilder();
			foreach (var c in (partNumber ?? "").Trim().ToUpperInvariant())
				if (char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') text.Append(c);
				else if (char.IsWhiteSpace(c) && text.Length > 0 && text[^1] != '-') text.Append('-');
			var baseText = text.ToString().Trim('-');
			if (baseText.Length > ProductLimits.Sku) baseText = baseText[..ProductLimits.Sku];
			if (baseText.Length > 0)
			{
				if (!taken.Contains(baseText)) return baseText;
				for (var n = 2; ; n++)
				{
					var suffix = $"-{n}";
					var candidate = baseText[..Math.Min(baseText.Length, ProductLimits.Sku - suffix.Length)] + suffix;
					if (!taken.Contains(candidate)) return candidate;
				}
			}
			var code = new string(sectionName.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).Take(3).ToArray());
			if (code.Length == 0) code = "ITM";
			for (var n = 1; ; n++)
			{
				var candidate = $"{code}-{n:D2}";
				if (!taken.Contains(candidate)) return candidate;
			}
		}
	}
}
