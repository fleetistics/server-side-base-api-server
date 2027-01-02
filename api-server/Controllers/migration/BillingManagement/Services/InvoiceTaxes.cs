using db_model.AccountManagement;
using db_model.BillingManagement;
using db_model.Contacts;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The sales tax of invoices of a company on state rules. A company that never switched on a state has no config here, and every caller then takes the
	/// path of the single tax rate. Static: no state.
	/// </summary>
	public static class InvoiceTaxes
	{
		public sealed record Config(DateTime StartedAt, Dictionary<string, BillingTaxState> States, List<BillingTaxLocalRate> Places)
		{
			public BillingTaxState? On(string? code) => code != null && States.GetValueOrDefault(code) is { IsOn: true } state ? state : null;
		}

		/// <summary>Null while the company never switched on a state. Read inside the transaction that writes the invoice.</summary>
		public static async Task<Config?> ConfigAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var startedAt = await repository.GetQueryable<BillingTaxSettings>(s => s.CompanyId == companyId).AsNoTracking().Select(s => s.StartedAt).FirstOrDefaultAsync(cancellationToken);
			if (startedAt == null) return null;
			var states = await repository.GetQueryable<BillingTaxState>(s => s.CompanyId == companyId).AsNoTracking().ToDictionaryAsync(s => s.Code, cancellationToken);
			var places = await repository.GetQueryable<BillingTaxLocalRate>(r => r.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken);
			return new Config(startedAt.Value, states, places);
		}

		public static Task<bool> StartedAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingTaxSettings>(s => s.CompanyId == companyId && s.StartedAt != null).AnyAsync(cancellationToken);

		/// <summary>The rate a quote or order copies. A company on state rules shows no tax there: it is added on the invoice, and an exempt buyer is told nothing.</summary>
		public static async Task<(decimal Rate, bool TaxLater)> QuoteRateAsync(IRepository repository, int companyId, bool exempt, CancellationToken cancellationToken)
		{
			if (await StartedAsync(repository, companyId, cancellationToken)) return (0m, !exempt);
			return (exempt ? 0m : (await BillingTaxReader.ReadAsync(repository, companyId, cancellationToken)).Rate, false);
		}

		public static Task<BillingInvoiceTax?> RowAsync(IRepository repository, int documentId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingInvoiceTax>(t => t.DocumentId == documentId).FirstOrDefaultAsync(cancellationToken);

		public static BillingInvoiceTax NewRow(bool quoteSilent = false) => new() { ChoiceId = BillingTaxChoice.Automatic, IsQuoteSilent = quoteSilent };

		/// <summary>
		/// Puts the tax on the document and on its row. <paramref name="readRates"/> reads state, place and rates from the address and the settings as they are
		/// now; without it the row keeps them. The row is not added to the repository here.
		/// </summary>
		public static async Task ApplyAsync(IRepository repository, Config config, BillingDocument document, IReadOnlyCollection<BillingDocumentLine> lines, BillingInvoiceTax row, bool readRates,
			CancellationToken cancellationToken)
		{
			if (readRates) await ReadRatesAsync(repository, config, document, row, cancellationToken);
			var items = await ItemsAsync(repository, lines, cancellationToken);
			var buyerId = document.BuyerCompanyId;
			var sellerId = document.SellerCompanyId;
			var exempt = await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == sellerId && a.CompanyId == buyerId).AsNoTracking().Select(a => a.TaxExempt).FirstOrDefaultAsync(cancellationToken);
			// The monthly run starts without tax, whatever it bills.
			var servicesOnly = document.BilledMonth != null || (items.Count > 0 && items.All(i => i.IsService));
			row.ReasonId = SalesTaxRules.Reason(row.ChoiceId, exempt, servicesOnly, row.IsStateUnknown, row.IsStateOff);

			var taxable = document.Subtotal - (document.DiscountAmount ?? 0m) + (document.ShippingCost ?? 0m);
			var amounts = row.ReasonId == BillingTaxReason.None
				? SalesTaxRules.Calculate(taxable, items, document.DiscountPercent ?? 0m, row.State, row.StateRate, row.LocalRate)
				: default;
			row.StateAmount = amounts.State;
			row.LocalAmount = amounts.Local;
			row.ExcessAmount = amounts.Excess;
			document.TaxRate = row.ReasonId == BillingTaxReason.None ? row.StateRate + row.LocalRate : 0m;
			document.TaxAmount = amounts.Tax;
			document.Total = taxable + amounts.Tax;
		}

		/// <summary>The tax lines of an invoice, for its seller and its customer alike: amounts, state and place, no reasons of the seller.</summary>
		public static List<InvoiceTaxLineDto> LinesOf(BillingInvoiceTax row)
		{
			var state = SalesTaxRules.Find(row.State)?.Name;
			if (row.ReasonId != BillingTaxReason.None)
				return [new InvoiceTaxLineDto { Label = row.ReasonId == BillingTaxReason.StateOff ? $"No sales tax in {state}" : "Sales tax", Amount = 0m }];
			var lines = new List<InvoiceTaxLineDto> { new() { Label = $"{state} state tax ({SalesTaxRules.Percent(row.StateRate)})", Amount = row.StateAmount } };
			if (row.Place != null) lines.Add(new InvoiceTaxLineDto { Label = $"{row.Place} local tax ({SalesTaxRules.Percent(row.LocalRate)})", Amount = row.LocalAmount });
			return lines;
		}

		public static InvoiceTaxDto ToDto(BillingInvoiceTax row, bool isDraft)
		{
			var notes = new List<string>();
			var state = SalesTaxRules.Find(row.State)?.Name;
			const string Off = " Tax was left off.";
			var reason = row.ReasonId switch
			{
				BillingTaxReason.Exempt => "Tax exempt account." + Off,
				BillingTaxReason.ServicesOnly => "Only services or subscriptions, or a monthly invoice." + Off,
				BillingTaxReason.Removed => "Removed by hand." + Off,
				BillingTaxReason.StateUnknown => "No state could be read from the address, so no sales tax is charged.",
				BillingTaxReason.StateOff => $"Sales tax is off for {state}.",
				_ => row.IsLocalMissing ? "Only state tax is charged: no local rate was found for this address." : null,
			};
			if (reason != null) notes.Add(reason);
			if (isDraft && row.IsQuoteSilent && row.ReasonId != BillingTaxReason.Exempt) notes.Add("The quote or order did not mention sales tax. Check before you issue.");
			return new InvoiceTaxDto
			{
				Lines = LinesOf(row), IsApplied = row.ReasonId == BillingTaxReason.None, NeedsState = row.ReasonId == BillingTaxReason.StateUnknown && row.ChoiceId == BillingTaxChoice.Automatic,
				State = row.State, ChosenState = row.ChosenState, ChosenPlace = row.ChosenPlace, Notes = notes,
			};
		}

		/// <summary>
		/// What an invoice with a tax row charged for one product, tax included. Net, state tax and local tax are each spread over the lines (and shipping) by
		/// running totals, so the parts of all lines add up to the invoice's figures.
		/// </summary>
		public static async Task<decimal> ChargedAsync(IRepository repository, BillingDocument invoice, BillingInvoiceTax row, IEnumerable<BillingDocumentLine> invoiceLines, int? productId,
			CancellationToken cancellationToken)
		{
			var lines = invoiceLines.Where(l => !l.IsRecurring).OrderBy(l => l.Position).ToList();
			var items = await ItemsAsync(repository, lines, cancellationToken);
			var discount = invoice.DiscountPercent ?? 0m;
			var net = lines.Select(l => l.LineAmount * (100m - discount) / 100m).ToList();
			// The local tax is on less than the line where a part of an item's price is left out.
			var local = net.Select((n, i) => Math.Max(0m, n - (row.State == "FL" && !items[i].IsService
				? items[i].Quantity * Math.Max(0m, items[i].UnitPrice * (100m - discount) / 100m - BillingTaxLimits.FloridaLocalCap) : 0m))).ToList();
			var shipping = invoice.ShippingCost ?? 0m;

			decimal Part(List<decimal> weights, decimal amount, decimal extra)
			{
				var all = weights.Sum() + extra;
				if (all == 0m) return 0m;
				decimal upTo = 0m, sum = 0m;
				for (var i = 0; i < lines.Count; i++)
				{
					var start = upTo;
					upTo += weights[i];
					if (lines[i].ProductId == productId) sum += DocumentRules.Round2(amount * upTo / all) - DocumentRules.Round2(amount * start / all);
				}
				return sum;
			}

			return Part(net, invoice.Subtotal - (invoice.DiscountAmount ?? 0m), 0m) + Part(net, row.StateAmount, shipping) + Part(local, row.LocalAmount, shipping);
		}

		private static async Task ReadRatesAsync(IRepository repository, Config config, BillingDocument document, BillingInvoiceTax row, CancellationToken cancellationToken)
		{
			var address = await AddressAsync(repository, document, cancellationToken);
			var state = SalesTaxRules.Find(row.ChosenState ?? address.State);
			row.State = state?.Code;
			row.IsStateUnknown = state == null;
			var on = config.On(state?.Code);
			row.IsStateOff = state != null && on == null;
			row.StateRate = on?.Rate ?? 0m;
			row.LocalRate = 0m;
			row.Place = null;
			row.IsLocalMissing = false;
			if (on == null || !state!.HasLocal) return;
			var places = config.Places.Where(p => p.State == state.Code).ToList();
			BillingTaxLocalRate? Hit(string? text) => SalesTaxRules.PlaceKey(text) is { Length: > 0 } key ? places.FirstOrDefault(p => p.PlaceKey == key) : null;
			if (SalesTaxRules.PlaceKey(row.ChosenPlace) == SalesTaxRules.NoPlace) return;
			// A chosen place wins, then the ZIP code, then the city. An address read for another state says nothing about places of the chosen one.
			var sameState = row.ChosenState == null || address.State == null || address.State == row.ChosenState;
			var found = row.ChosenPlace != null ? Hit(row.ChosenPlace) : sameState ? Hit(address.Zip is { Length: >= 5 } zip ? zip[..5] : address.Zip) ?? Hit(address.City) : null;
			if (found == null) { row.IsLocalMissing = true; return; }
			row.Place = found.Place;
			row.LocalRate = found.Rate;
		}

		/// <summary>
		/// The first address there is: the site of the order, else the ship-to address; the job's address; the customer's billing address. An address whose state
		/// cannot be read gives no state: the next one is not tried.
		/// </summary>
		private static async Task<SalesTaxRules.Address> AddressAsync(IRepository repository, BillingDocument document, CancellationToken cancellationToken)
		{
			var sellerId = document.SellerCompanyId;
			if (document.SourceOrderId is { } orderId)
			{
				var order = await repository.GetQueryable<BillingDocument>(o => o.Id == orderId && o.SellerCompanyId == sellerId).AsNoTracking().Select(o => new { o.ShipToAddress }).FirstOrDefaultAsync(cancellationToken);
				// A ship-to address typed over on the draft stands before the order's site.
				if (order != null && order.ShipToAddress == document.ShipToAddress)
				{
					var site = await repository.GetQueryable<BillingOrderSite>(s => s.OrderId == orderId).AsNoTracking().Select(s => new { s.Street, s.City, s.State, s.Zip }).FirstOrDefaultAsync(cancellationToken);
					if (site != null && (Has(site.Street) || Has(site.City) || Has(site.State) || Has(site.Zip))) return Of(site.State, site.Zip, site.City);
				}
			}
			if (Has(document.ShipToAddress)) return SalesTaxRules.Read(document.ShipToAddress!);
			if (document.ContextId == BillingDocumentContext.Job && document.SourceId is { } jobId)
			{
				var job = await repository.GetQueryable<Job>(j => j.Id == jobId && j.CompanyId == sellerId).AsNoTracking().Select(j => new { j.Street, j.City, j.State, j.Zip }).FirstOrDefaultAsync(cancellationToken);
				if (job != null && (Has(job.Street) || Has(job.City) || Has(job.State) || Has(job.Zip))) return Of(job.State, job.Zip, job.City);
			}
			var buyerId = document.BuyerCompanyId;
			var billing = await BuyerContactReader.ReadAsync(repository, buyerId, cancellationToken);
			if (Has(billing?.Address)) return SalesTaxRules.Read(billing!.Address!);
			var location = await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == buyerId && l.IsBilling).AsNoTracking().OrderBy(l => l.Id).Select(l => new { l.Street, l.City, l.State, l.Zip }).FirstOrDefaultAsync(cancellationToken);
			return location == null ? default : Of(location.State, location.Zip, location.City);

			static bool Has(string? text) => !string.IsNullOrWhiteSpace(text);
			static SalesTaxRules.Address Of(string? state, string? zip, string? city) => new(SalesTaxRules.StateCode(state), zip?.Trim(), city?.Trim());
		}

		/// <summary>The one-time lines as the calculation needs them. A service or subscription: by product category, a catalog detail that is not taxable, or the access fee.</summary>
		private static async Task<List<SalesTaxRules.Item>> ItemsAsync(IRepository repository, IReadOnlyCollection<BillingDocumentLine> lines, CancellationToken cancellationToken)
		{
			var ids = lines.Where(l => !l.IsRecurring && l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
			var services = new HashSet<int>();
			if (ids.Count > 0)
			{
				services.UnionWith(await repository.GetQueryable<Product>(p => ids.Contains(p.Id)
						&& (p.CategoryId == ProductCategory.Subscription || p.CategoryId == ProductCategory.Support || p.CategoryId == ProductCategory.Service)).Select(p => p.Id).ToListAsync(cancellationToken));
				services.UnionWith(await repository.GetQueryable<BillingProductDetail>(d => ids.Contains(d.ProductId) && !d.Taxable).Select(d => d.ProductId).ToListAsync(cancellationToken));
			}
			return lines.Where(l => !l.IsRecurring)
				.Select(l => new SalesTaxRules.Item(l.Quantity, l.UnitPrice, l.ProductId is { } id ? services.Contains(id) : AccessFeeLines.IsFee(l))).ToList();
		}
	}
}
