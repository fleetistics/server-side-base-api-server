using db_model.Inventory;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	/// <summary>An item as check-outs and kits show it. <c>Usable</c>: not archived and not a service.</summary>
	public sealed record StockItemInfo(int Id, string Name, string PartNumber, string? LocationName, bool HasPicture, int OnHand, decimal UnitCost, bool Usable);

	public sealed partial class StockService
	{
		public async Task<bool> SeesItemsAsync(int companyId, int userId, IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (reach.IsAll) return true;
			var wanted = ids.Distinct().ToList();
			return await Items(reach).CountAsync(i => wanted.Contains(i.Id), cancellationToken) == wanted.Count;
		}

		public async Task<Dictionary<int, StockItemInfo>> ItemsAsync(int companyId, IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
		{
			var rows = await Rows(companyId).Where(r => ids.Contains(r.Item.Id)).ToListAsync(cancellationToken);
			return rows.ToDictionary(r => r.Item.Id, Info);
		}

		public async Task<List<CheckoutItemOptionDto>> CheckoutItemsAsync(int companyId, int userId, string? search, CancellationToken cancellationToken)
		{
			var rows = Filtered(await access.ReachAsync(companyId, userId, cancellationToken), new StockQuery(search, null, null, null, null, null, false, false)).Where(r => r.Item.Quantity != null);
			var found = await Ordered(rows).Take(Options).ToListAsync(cancellationToken);
			return found.Select(r => new CheckoutItemOptionDto
			{
				Id = r.Item.Id, Name = r.Name, PartNumber = r.PartNumber, OnHand = r.Item.Quantity ?? 0, UnitCost = r.Item.UnitCost,
				LocationName = r.LocationName, HasPicture = r.HasPicture,
			}).ToList();
		}

		private static StockItemInfo Info(Row r) => new(r.Item.Id, r.Name, r.PartNumber, r.LocationName, r.HasPicture, r.Item.Quantity ?? 0, r.Item.UnitCost,
			r.Item.ArchivedDate == null && r.Item.Quantity != null);
	}
}
