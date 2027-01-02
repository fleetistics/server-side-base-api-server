using System.Globalization;
using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>How one buyer's monthly invoices carry the application access fee. <see cref="Start"/> null: no fee, and <see cref="Note"/> says why when staff should know.</summary>
	public sealed record AccessFeeSetting(decimal Rate, DateOnly? Start, string? Note)
	{
		public static readonly AccessFeeSetting None = new(0m, null, null);
	}

	/// <summary>One plan line of a monthly invoice with what its fee is made of. <see cref="From"/> is the month's first day, or the start day of first days.</summary>
	public sealed record FeeBase(BillingDocumentLine Line, string Plan, decimal Units, DateOnly From, bool IsFirstDays);

	/// <summary>
	/// The application access fee on monthly invoices. Only a SiteOwner seller charges it, and only to an account with the fee on, a rate above 0 and a start month. The run, the preview and the next
	/// invoice all use <see cref="Add"/>. Fee lines have no product and no charge, so the claims of a run never see them.
	/// </summary>
	public static class AccessFeeLines
	{
		public const string NotInBook = "No access fee: this company is not in your account list.";
		public const string NotStarted = "Access fee not started.";

		public static bool IsFee(BillingDocumentLine line) => line.ProductId == null && line.Sku == AccountFee.Sku;

		public static async Task<Dictionary<int, AccessFeeSetting>> ReadAsync(IRepository repository, int sellerId, List<int> buyers, CancellationToken cancellationToken)
		{
			if (buyers.Count == 0 || !await repository.GetQueryable<Company>(c => c.Id == sellerId && c.PermissionLevelId == CompanyPermissionLevel.SiteOwner).AnyAsync(cancellationToken)) return [];
			var rows = await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && buyers.Contains(a.CompanyId)).AsNoTracking()
				.Select(a => new { a.CompanyId, a.FeeEnabled, a.FeeRate, a.FeeStartMonth }).ToDictionaryAsync(a => a.CompanyId, cancellationToken);
			return buyers.Distinct().ToDictionary(id => id, id =>
			{
				if (!rows.TryGetValue(id, out var a)) return new AccessFeeSetting(0m, null, NotInBook);
				if (!a.FeeEnabled || a.FeeRate <= 0) return AccessFeeSetting.None;
				return a.FeeStartMonth == null ? new AccessFeeSetting(a.FeeRate, null, NotStarted) : new AccessFeeSetting(a.FeeRate, a.FeeStartMonth, null);
			});
		}

		/// <summary>The invoice lines: each plan line, with its fee directly below when it has an amount and its own month is not before the start. Numbered again.</summary>
		public static List<BillingDocumentLine> Add(IReadOnlyList<FeeBase> plans, AccessFeeSetting? setting)
		{
			var lines = new List<BillingDocumentLine>();
			foreach (var p in plans)
			{
				lines.Add(p.Line);
				if (setting?.Start is not { } start || p.Line.LineAmount <= 0 || DocumentRules.FirstOfMonth(p.From) < start) continue;
				if (FeeLine(p, setting.Rate) is { } fee) lines.Add(fee);
			}
			for (var i = 0; i < lines.Count; i++) lines[i].Position = i + 1;
			return lines;
		}

		private static BillingDocumentLine? FeeLine(FeeBase p, decimal rate)
		{
			var days = DateTime.DaysInMonth(p.From.Year, p.From.Month);
			var billed = days - p.From.Day + 1;
			var quantity = p.IsFirstDays ? 1m : p.Units;
			var price = p.IsFirstDays ? DocumentRules.Round2(p.Units * rate * billed / days) : rate;
			var amount = DocumentRules.LineAmount(quantity, price);
			if (amount <= 0) return null;
			var culture = CultureInfo.InvariantCulture;
			var description = p.IsFirstDays
				? $"{p.Plan} · {p.From.ToString("MMM d", culture)} to {new DateOnly(p.From.Year, p.From.Month, days).ToString("MMM d, yyyy", culture)}: {p.Units.ToString("0.##", culture)} × ${rate.ToString("0.00", culture)} × {billed}/{days} days"
				: $"{p.Plan} · {p.From.ToString("MMM yyyy", culture)}";
			return new BillingDocumentLine
			{
				Sku = AccountFee.Sku, Name = AccountFee.Name, Description = description, Unit = "month", Quantity = quantity, UnitPrice = price, LineAmount = amount, IsRecurring = false,
			};
		}
	}
}
