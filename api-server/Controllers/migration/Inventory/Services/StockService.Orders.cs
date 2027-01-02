using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public sealed partial class StockService
	{
		/// <summary>With ids: exactly those items, archived ones included. Without: the first ones that can be ordered, services among them.</summary>
		public async Task<List<VendorOrderItemDto>> OrderItemsAsync(int companyId, int userId, IReadOnlyCollection<int>? ids, string? search, CancellationToken cancellationToken)
		{
			var rows = ids is { Count: > 0 }
				? Rows(companyId).Where(r => ids.Contains(r.Item.Id))
				: Ordered(Filtered(await access.ReachAsync(companyId, userId, cancellationToken), new StockQuery(search, null, null, null, null, null, false, false))).Take(Options);
			var found = await rows.ToListAsync(cancellationToken);
			return found.Select(r => new VendorOrderItemDto
			{
				Id = r.Item.Id, Name = r.Name, PartNumber = r.PartNumber, UnitCost = r.Item.UnitCost, BundlePrice = r.Item.BundlePrice, BundleQuantity = r.Item.BundleQuantity,
				MinOrder = r.Item.MinOrder, OnHand = r.Item.Quantity, Archived = r.Item.ArchivedDate != null,
			}).ToList();
		}

		/// <summary>The name of a vendor the user can choose, or null.</summary>
		public Task<string?> VendorNameAsync(int companyId, int userId, int vendorId, CancellationToken cancellationToken) =>
			Vendors(companyId, userId).Where(c => c.Id == vendorId).Select(c => (string?)c.Name).SingleOrDefaultAsync(cancellationToken);
	}
}
