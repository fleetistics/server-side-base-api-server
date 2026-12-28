using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using db_model.BillingManagement;
using Npgsql;

namespace api_server.BillingManagement
{
	/// <summary>The rules of a product, shared by the create and put bodies and the service. Pure.</summary>
	public static partial class ProductRules
	{
		[GeneratedRegex("^[A-Za-z0-9._-]+$")]
		private static partial Regex SkuPattern();

		private static readonly short[] Categories = [ProductCategory.Subscription, ProductCategory.Hardware, ProductCategory.Service, ProductCategory.Support, ProductCategory.Fee];
		private static readonly short[] Units = [PricingUnit.Users, PricingUnit.Assets, PricingUnit.Items, PricingUnit.Other];
		private static readonly short[] Levels = [ProductServiceLevel.Account, ProductServiceLevel.PerUser];

		public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		/// <summary>The errors of the whole form, keyed by DTO property name (tiers as <c>Tiers[i].Field</c>).</summary>
		public static IEnumerable<ValidationResult> Check(ProductWriteDto d)
		{
			foreach (var e in Text(d.Sku, "Sku", ProductLimits.Sku, true)) yield return e;
			var sku = d.Sku?.Trim();
			if (!string.IsNullOrEmpty(sku) && sku.Length <= ProductLimits.Sku && !SkuPattern().IsMatch(sku))
				yield return new ValidationResult("Sku may contain only letters, digits, '-', '_' and '.'.", ["Sku"]);
			foreach (var e in Text(d.Name, "Name", ProductLimits.Name, true)) yield return e;
			foreach (var e in Text(d.Description, "Description", ProductLimits.Description, false)) yield return e;
			foreach (var e in Text(d.Unit, "Unit", ProductLimits.Unit, false)) yield return e;
			foreach (var e in Text(d.VendorContact, "VendorContact", ProductLimits.VendorContact, false)) yield return e;
			foreach (var e in Text(d.VendorPhone, "VendorPhone", ProductLimits.VendorPhone, false)) yield return e;
			if (!Categories.Contains(d.CategoryId)) yield return new ValidationResult("CategoryId is not a known category.", ["CategoryId"]);
			if (!Levels.Contains(d.ServiceLevelId)) yield return new ValidationResult("ServiceLevelId is not a known service level.", ["ServiceLevelId"]);
			if (d.Price is { } price) foreach (var e in Money(price, "Price")) yield return e;
			if (d.ServiceLevelId == ProductServiceLevel.PerUser && (d.MaxLicenses is not { } l || l < 1 || l > ProductLimits.MaxLicenses))
				yield return new ValidationResult($"MaxLicenses must be between 1 and {ProductLimits.MaxLicenses:N0} for the Per user level.", ["MaxLicenses"]);
			foreach (var e in CheckTiers(d.Tiers)) yield return e;
		}

		private static IEnumerable<ValidationResult> CheckTiers(List<ProductTierDto>? tiers)
		{
			if (tiers == null) yield break;
			if (tiers.Count > ProductLimits.MaxTiers) { yield return new ValidationResult($"A product may have at most {ProductLimits.MaxTiers} tiers.", ["Tiers"]); yield break; }
			var valid = new bool[tiers.Count];
			for (var i = 0; i < tiers.Count; i++)
			{
				var t = tiers[i];
				if (t == null) { yield return new ValidationResult("A tier must not be null.", [$"Tiers[{i}]"]); continue; }
				var ok = true;
				if (!Units.Contains(t.PricingUnitId)) { ok = false; yield return new ValidationResult("PricingUnitId is not a known pricing unit.", [$"Tiers[{i}].PricingUnitId"]); }
				if (t.FromQty < 0 || t.FromQty > ProductLimits.MaxQty) { ok = false; yield return new ValidationResult($"FromQty must be between 0 and {ProductLimits.MaxQty:N0}.", [$"Tiers[{i}].FromQty"]); }
				if (t.ToQty is { } to && (to < 0 || to > ProductLimits.MaxQty)) { ok = false; yield return new ValidationResult($"ToQty must be between 0 and {ProductLimits.MaxQty:N0}.", [$"Tiers[{i}].ToQty"]); }
				else if (t.ToQty is { } to2 && to2 < t.FromQty) { ok = false; yield return new ValidationResult("ToQty must not be less than FromQty.", [$"Tiers[{i}].ToQty"]); }
				foreach (var e in Money(t.WholesalePrice, $"Tiers[{i}].WholesalePrice")) { ok = false; yield return e; }
				foreach (var e in Money(t.RetailPrice, $"Tiers[{i}].RetailPrice")) { ok = false; yield return e; }
				valid[i] = ok;
			}
			// Overlap per pricing unit: ranges that touch overlap too (To = other From). The error goes on the later tier.
			for (var j = 1; j < tiers.Count; j++)
			{
				if (!valid[j]) continue;
				for (var i = 0; i < j; i++)
				{
					if (!valid[i] || tiers[i].PricingUnitId != tiers[j].PricingUnitId) continue;
					if (tiers[j].FromQty <= (tiers[i].ToQty ?? int.MaxValue) && tiers[i].FromQty <= (tiers[j].ToQty ?? int.MaxValue))
					{
						yield return new ValidationResult("This tier overlaps another tier of the same pricing unit.", [$"Tiers[{j}].FromQty"]);
						break;
					}
				}
			}
		}

		private static IEnumerable<ValidationResult> Money(decimal value, string field)
		{
			if (value < 0 || value > ProductLimits.MaxPrice) yield return new ValidationResult($"{field.Split('.').Last()} must be between 0 and 1,000,000.00.", [field]);
			else if (decimal.Round(value, 2) != value) yield return new ValidationResult($"{field.Split('.').Last()} may have at most 2 decimals.", [field]);
		}

		/// <summary>Text lengths are UTF-16 code units after trimming; the raw input is capped at limit + slack so a huge body is refused before it is trimmed.</summary>
		private static IEnumerable<ValidationResult> Text(string? raw, string field, int limit, bool required)
		{
			if (raw == null) { if (required) yield return new ValidationResult($"{field} is required.", [field]); yield break; }
			if (raw.Length > limit + ProductLimits.RawSlack) { yield return new ValidationResult($"{field} must be at most {limit} characters.", [field]); yield break; }
			var length = raw.Trim().Length;
			if (length == 0 && required) yield return new ValidationResult($"{field} is required.", [field]);
			else if (length > limit) yield return new ValidationResult($"{field} must be at most {limit} characters.", [field]);
		}

		/// <summary>The outcome a violated constraint stands for on a write of a product; null for any other database error (it stays a 500).</summary>
		public static BillingManagementOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_bill_product_sku") => BillingManagementOutcome.SkuTaken,
			_ => null,
		};

		/// <summary>The exact version token: the UTC LatestUpdate as ticks, in decimal. (The wire format of DateTime is whole seconds, too coarse for a stale check.)</summary>
		public static string Version(DateTime latestUpdate) => DateTime.SpecifyKind(latestUpdate, DateTimeKind.Utc).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

		public static bool TryParseVersion(string? text, out long ticks)
		{
			ticks = 0;
			return !string.IsNullOrWhiteSpace(text) && long.TryParse(text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ticks) && ticks > 0;
		}

		public static ProductDto ToDto(Product p, string? vendorName, IEnumerable<PriceTier> tiers, bool priceNotSet) => new()
		{
			Id = p.Id, Sku = p.Sku, Name = p.Name, Description = p.Description, CategoryId = p.CategoryId, Price = p.Price, Unit = p.Unit, IsActive = p.IsActive,
			ServiceLevelId = p.ServiceLevelId, MaxLicenses = p.MaxLicenses, VendorCompanyId = p.VendorCompanyId, VendorName = vendorName, VendorContact = p.VendorContact, VendorPhone = p.VendorPhone,
			Tiers = tiers.OrderBy(t => t.PricingUnitId).ThenBy(t => t.FromQty).Select(t => new ProductTierDto { PricingUnitId = t.PricingUnitId, FromQty = t.FromQty, ToQty = t.ToQty, WholesalePrice = t.WholesalePrice, RetailPrice = t.RetailPrice }).ToList(),
			Version = Version(p.LatestUpdate), PriceNotSet = priceNotSet,
		};
	}
}
