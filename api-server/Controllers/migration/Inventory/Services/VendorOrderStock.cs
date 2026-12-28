using db_model.Inventory;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public static class VendorOrderStock
	{
		/// <summary>The units of an item that issued orders are still waiting for.</summary>
		public static Task<long> UnitsOnOrderAsync(IRepository repository, int companyId, int itemId, CancellationToken cancellationToken) =>
			Waiting(repository, companyId).Where(w => w.ItemId == itemId).Select(w => w.Units).SumAsync(cancellationToken);

		/// <summary>The same units for every item that has some.</summary>
		public static Task<Dictionary<int, long>> UnitsOnOrderByItemAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			Waiting(repository, companyId).GroupBy(w => w.ItemId).Select(g => new { g.Key, Units = g.Sum(w => w.Units) }).ToDictionaryAsync(g => g.Key, g => g.Units, cancellationToken);

		private sealed class Line
		{
			public int ItemId { get; init; }
			public long Units { get; init; }
		}

		private static IQueryable<Line> Waiting(IRepository repository, int companyId) =>
			from o in repository.GetQueryable<VendorOrder>(o => o.CompanyId == companyId && o.StatusId == VendorOrderStatus.Issued)
			join l in repository.GetQueryable<VendorOrderLine>() on o.Id equals l.OrderId
			select new Line { ItemId = l.ItemId, Units = l.Quantity - l.Received };

		public static string UnitsOnOrderMessage(long units) =>
			units == 1 ? "1 unit is on order. Receive it or close the order first." : $"{units:N0} units are on order. Receive them or close the order first.";
	}
}
