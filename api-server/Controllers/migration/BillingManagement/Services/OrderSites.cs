using System.Text.RegularExpressions;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>The rules of the delivery and installation details, and their reading and storing.</summary>
	public static partial class OrderSites
	{
		/// <summary>The quote or order has devices: the address and the contact are required.</summary>
		public const string Required = "required";
		/// <summary>Services and no devices: the fields are shown, all optional.</summary>
		public const string Optional = "optional";
		/// <summary>Plans and fees only: nothing is asked.</summary>
		public const string None = "none";

		[GeneratedRegex("^[A-Z]{2}$")]
		private static partial Regex StateCode();

		[GeneratedRegex(@"^\d{5}(-\d{4})?$")]
		private static partial Regex ZipCode();

		/// <summary>What a document asks for, and whether it has a service line (only then an install date is asked).</summary>
		public static async Task<(string Mode, bool AsksInstallDate)> ModeAsync(IRepository repository, int documentId, CancellationToken cancellationToken)
		{
			var categories = await (from l in repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == documentId && !l.IsRecurring).AsNoTracking()
									join s in repository.GetQueryable<BillingSalesLine>().AsNoTracking() on l.Id equals s.LineId
									select s.CategoryId).ToListAsync(cancellationToken);
			var service = categories.Contains(ProductCategory.Service);
			return (categories.Contains(ProductCategory.Hardware) ? Required : service ? Optional : None, service);
		}

		/// <summary>
		/// The entered values trimmed; null when nothing is asked or nothing was entered. Problems go to <paramref name="errors"/> under "Site.Field".
		/// An install date has to be after <paramref name="today"/> unless it is the one already stored.
		/// </summary>
		public static SalesSiteDto? Check(SalesSiteDto? input, string mode, bool asksInstallDate, DateOnly today, DateOnly? storedInstallDate, Dictionary<string, string[]> errors)
		{
			if (mode == None) return null;
			string? Text(string? value, string field, int max)
			{
				var text = QuoteRules.Normalize(value);
				if (text == null) return null;
				if (text.Length > max) errors[$"Site.{field}"] = [$"At most {max} characters."];
				else if (CardNumberRule.Holds(text)) errors[$"Site.{field}"] = [CardNumberRule.Message];
				return text;
			}
			var site = new SalesSiteDto
			{
				Street = Text(input?.Street, "Street", OrderCareLimits.Street), City = Text(input?.City, "City", OrderCareLimits.City), State = QuoteRules.Normalize(input?.State)?.ToUpperInvariant(),
				Zip = QuoteRules.Normalize(input?.Zip), ContactName = Text(input?.ContactName, "ContactName", OrderCareLimits.ContactName), ContactPhone = Text(input?.ContactPhone, "ContactPhone", OrderCareLimits.ContactPhone),
				InstallDate = asksInstallDate ? input?.InstallDate : null, AccessNotes = Text(input?.AccessNotes, "AccessNotes", OrderCareLimits.AccessNotes),
			};
			if (mode == Required)
			{
				if (site.Street == null) errors["Site.Street"] = ["Enter the street to deliver to."];
				if (site.City == null) errors["Site.City"] = ["Enter the city."];
				if (site.State == null) errors["Site.State"] = ["Enter the state as two letters, such as FL."];
				if (site.Zip == null) errors["Site.Zip"] = ["Enter a 5-digit ZIP code."];
				if (site.ContactName == null) errors["Site.ContactName"] = ["Enter who we meet on site."];
				if (site.ContactPhone == null) errors["Site.ContactPhone"] = ["Enter a 10-digit phone number for the site contact."];
			}
			if (site.State != null && !StateCode().IsMatch(site.State)) errors["Site.State"] = ["Enter the state as two letters, such as FL."];
			if (site.Zip != null && !ZipCode().IsMatch(site.Zip)) errors["Site.Zip"] = ["Enter a 5-digit ZIP code."];
			if (site.ContactPhone != null && TenDigits(site.ContactPhone) == false) errors["Site.ContactPhone"] = ["Enter a 10-digit phone number for the site contact."];
			if (site.InstallDate is { } day && day != storedInstallDate && day <= today) errors["Site.InstallDate"] = ["Pick an install date after today."];
			var empty = site.Street == null && site.City == null && site.State == null && site.Zip == null && site.ContactName == null && site.ContactPhone == null && site.InstallDate == null && site.AccessNotes == null;
			return empty ? null : site;
		}

		private static bool TenDigits(string phone)
		{
			var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
			return digits.Length == 10 || (digits.Length == 11 && digits[0] == '1');
		}

		/// <summary>One line, as it is stored on the order.</summary>
		public static string? Address(SalesSiteDto? site)
		{
			if (site?.Street == null) return null;
			var text = string.Join(", ", new[] { site.Street, site.City, $"{site.State} {site.Zip}".Trim() }.Where(p => !string.IsNullOrWhiteSpace(p)));
			return text.Length > OrderLimits.ShipToAddress ? text[..OrderLimits.ShipToAddress] : text;
		}

		public static async Task<SalesSiteDto?> ReadAsync(IRepository repository, int orderId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<BillingOrderSite>(s => s.OrderId == orderId).AsNoTracking()
				.Select(s => new SalesSiteDto { Street = s.Street, City = s.City, State = s.State, Zip = s.Zip, ContactName = s.ContactName, ContactPhone = s.ContactPhone, InstallDate = s.InstallDate, AccessNotes = s.AccessNotes })
				.FirstOrDefaultAsync(cancellationToken);

		/// <summary>Writes the order's row (the caller saves).</summary>
		public static void Set(BillingOrderSite row, SalesSiteDto? site, int userId)
		{
			row.Street = site?.Street;
			row.City = site?.City;
			row.State = site?.State;
			row.Zip = site?.Zip;
			row.ContactName = site?.ContactName;
			row.ContactPhone = site?.ContactPhone;
			row.InstallDate = site?.InstallDate;
			row.AccessNotes = site?.AccessNotes;
			row.UpdatedByUserId = userId;
		}

		/// <summary>The caller's own saved locations in this company, the default first.</summary>
		public static Task<List<SavedLocationDto>> SavedAsync(IRepository repository, int userId, int buyerCompanyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingDeliveryLocation>(l => l.UserId == userId && l.BuyerCompanyId == buyerCompanyId).AsNoTracking()
				.OrderByDescending(l => l.IsDefault).ThenByDescending(l => l.Id).Take(OrderCareLimits.SavedLocations)
				.Select(l => new SavedLocationDto { Id = l.Id, IsDefault = l.IsDefault, Street = l.Street, City = l.City, State = l.State, Zip = l.Zip, ContactName = l.ContactName, ContactPhone = l.ContactPhone, AccessNotes = l.AccessNotes })
				.ToListAsync(cancellationToken);

		/// <summary>Keeps the location for this person and makes it their default (the caller saves). The install date is not kept.</summary>
		public static async Task RememberAsync(IRepository repository, int userId, int buyerCompanyId, SalesSiteDto site, CancellationToken cancellationToken)
		{
			if (site.Street == null) return;
			var mine = await repository.GetQueryable<BillingDeliveryLocation>(l => l.UserId == userId && l.BuyerCompanyId == buyerCompanyId).OrderBy(l => l.Id).ToListAsync(cancellationToken);
			bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
			var hit = mine.FirstOrDefault(l => Same(l.Street, site.Street) && Same(l.City, site.City) && Same(l.State, site.State) && Same(l.Zip, site.Zip));
			// A full list gives its oldest place to the new one.
			if (hit == null && mine.Count >= OrderCareLimits.SavedLocations) hit = mine.FirstOrDefault(l => !l.IsDefault) ?? mine[0];
			if (hit == null)
			{
				hit = new BillingDeliveryLocation { UserId = userId, BuyerCompanyId = buyerCompanyId };
				repository.Create(hit);
			}
			foreach (var other in mine) other.IsDefault = false;
			(hit.Street, hit.City, hit.State, hit.Zip, hit.ContactName, hit.ContactPhone, hit.AccessNotes) = (site.Street, site.City, site.State, site.Zip, site.ContactName, site.ContactPhone, site.AccessNotes);
			hit.IsDefault = true;
		}
	}
}
