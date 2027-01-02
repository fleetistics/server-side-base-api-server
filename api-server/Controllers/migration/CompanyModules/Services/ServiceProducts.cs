using api_server.BillingManagement;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyModules
{
	/// <summary>A catalog product as offers and packages read it. <see cref="IsSellable"/>: active, recurring category and a price above 0.</summary>
	public sealed record ServiceProduct(int Id, int SellerCompanyId, string Sku, string Name, string Unit, decimal ListPrice, bool IsSellable, List<DocumentRules.TierInfo> Tiers)
	{
		/// <summary>Null when no price can be shown: a missing price is never 0.</summary>
		public decimal? Price => IsSellable ? ListPrice : null;

		/// <summary>The monthly amount of a quantity at the catalog price.</summary>
		public decimal MonthlyOf(int quantity) => DocumentRules.MonthlyOf(DocumentRules.LineAmount(quantity, DocumentRules.TierPrice(ListPrice, Tiers, quantity, null)), Unit);

		/// <summary>The volume prices of the unit a request is priced in.</summary>
		public List<ServiceTierDto> VolumePrices()
		{
			if (!IsSellable || Tiers.Count == 0) return [];
			var unit = Tiers.Min(t => t.PricingUnitId);
			return Tiers.Where(t => t.PricingUnitId == unit).OrderBy(t => t.FromQty).Select(t => new ServiceTierDto { FromQty = t.FromQty, ToQty = t.ToQty, Price = t.RetailPrice }).ToList();
		}

		public static async Task<Dictionary<int, ServiceProduct>> ReadAsync(IRepository repository, IQueryable<Product> products, CancellationToken cancellationToken)
		{
			var rows = await (from p in products.AsNoTracking()
							  join c in repository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
							  orderby p.Sku
							  select new { p.Id, p.SellerCompanyId, p.Sku, p.Name, p.Unit, p.Price, p.IsActive, c.IsRecurring }).ToListAsync(cancellationToken);
			var ids = rows.Select(r => r.Id).ToList();
			var unpriced = (await repository.GetQueryable<BillingProductDetail>(d => d.PriceNotSet && ids.Contains(d.ProductId)).AsNoTracking().Select(d => d.ProductId).ToListAsync(cancellationToken)).ToHashSet();
			var tiers = (await repository.GetQueryable<PriceTier>(t => ids.Contains(t.ProductId)).AsNoTracking().Select(t => new { t.ProductId, t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice })
				.ToListAsync(cancellationToken)).ToLookup(t => t.ProductId);
			return rows.ToDictionary(r => r.Id, r => new ServiceProduct(r.Id, r.SellerCompanyId, r.Sku, r.Name, r.Unit, r.Price, r.IsActive && r.IsRecurring && r.Price > 0 && !unpriced.Contains(r.Id),
				tiers[r.Id].Select(t => new DocumentRules.TierInfo(t.Id, t.PricingUnitId, t.FromQty, t.ToQty, t.RetailPrice)).ToList()));
		}

		public static Task<Dictionary<int, ServiceProduct>> ReadAsync(IRepository repository, IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
			ReadAsync(repository, repository.GetQueryable<Product>(p => ids.Contains(p.Id)), cancellationToken);
	}
}
