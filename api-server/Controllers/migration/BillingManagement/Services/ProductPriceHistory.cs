using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;

namespace api_server.BillingManagement
{
	/// <summary>The price history of a product, written by both pages that change prices. Call it inside the transaction that holds the product's row lock.</summary>
	public static class ProductPriceHistory
	{
		/// <summary>The prices of a product at one moment. Price null = no price yet. Tiers: retail price by pricing unit and from-quantity.</summary>
		public sealed record Prices(decimal? Price, Dictionary<(short Unit, int From), decimal> Tiers)
		{
			public static Prices Of(decimal price, bool priceNotSet, IEnumerable<PriceTier> tiers) =>
				new(priceNotSet ? null : price, tiers.GroupBy(t => (t.PricingUnitId, t.FromQty)).ToDictionary(g => g.Key, g => g.First().RetailPrice));
		}

		/// <summary>Adds one row per price that differs; the caller saves.</summary>
		public static void Add(IRepository repository, int productId, int userId, DateTime now, Prices before, Prices after)
		{
			void Row(short? unit, int? from, decimal? old, decimal? @new)
			{
				if (old == @new) return;
				repository.Create(new BillingProductPriceChange { ProductId = productId, PricingUnitId = unit, FromQty = from, OldPrice = old, NewPrice = @new, UserId = userId, Date = now });
			}
			Row(null, null, before.Price, after.Price);
			foreach (var key in before.Tiers.Keys.Union(after.Tiers.Keys).Order())
				Row(key.Unit, key.From, before.Tiers.TryGetValue(key, out var old) ? old : null, after.Tiers.TryGetValue(key, out var @new) ? @new : null);
		}
	}
}
