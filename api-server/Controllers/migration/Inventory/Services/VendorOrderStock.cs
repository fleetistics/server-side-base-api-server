using db_model.Inventory;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public static class VendorOrderStock
	{
		/// <summary>The units of an item that issued orders are still waiting for.</summary>
		public static Task<long> UnitsOnOrderAsync(IRepository repository, int companyId, int itemId, CancellationToken cancellationToken) =>
			(from o in repository.GetQueryable<VendorOrder>(o => o.CompanyId == companyId && o.StatusId == VendorOrderStatus.Issued)
			 join l in repository.GetQueryable<VendorOrderLine>(l => l.ItemId == itemId) on o.Id equals l.OrderId
			 select (long)(l.Quantity - l.Received)).SumAsync(cancellationToken);

		public static string UnitsOnOrderMessage(long units) =>
			units == 1 ? "1 unit is on order. Receive it or close the order first." : $"{units:N0} units are on order. Receive them or close the order first.";
	}
}
