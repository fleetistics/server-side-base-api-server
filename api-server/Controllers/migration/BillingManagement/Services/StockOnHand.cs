using db_model.Inventory;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>What a company has in stock per product: the quantities of its stock items of the product that are not archived. A product without such an item is missing.</summary>
	public static class StockOnHand
	{
		public static async Task<Dictionary<int, int>> ReadAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<StockItem>(x => x.CompanyId == companyId && x.ProductId != null && x.Quantity != null && x.ArchivedDate == null).AsNoTracking()
				.GroupBy(x => x.ProductId!.Value).Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity!.Value) }).ToDictionaryAsync(g => g.ProductId, g => g.Quantity, cancellationToken);
	}
}
