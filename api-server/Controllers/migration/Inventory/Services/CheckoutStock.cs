using db_model.Inventory;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public static class CheckoutStock
	{
		/// <summary>The check-outs of items and kits of the caller's level, and always those the caller holds.</summary>
		public static IQueryable<StockCheckout> Seen(IRepository repository, api_server.OrgAccess.IOrgAccessService access, api_server.OrgAccess.OrgReach reach)
		{
			var companyId = reach.CompanyId;
			var checkouts = repository.GetQueryable<StockCheckout>(c => c.CompanyId == companyId);
			if (reach.IsAll) return checkouts;
			var me = reach.UserId;
			var items = access.OnUnits(reach, repository.GetQueryable<StockItem>(i => i.CompanyId == companyId), i => i.OrgUnitId).Select(i => (int?)i.Id);
			var kits = access.OnUnits(reach, repository.GetQueryable<StockAssembly>(a => a.CompanyId == companyId), a => a.OrgUnitId).Select(a => (int?)a.Id);
			return checkouts.Where(c => c.PersonUserId == me || items.Contains(c.ItemId) || kits.Contains(c.AssemblyId));
		}

		/// <summary>The units of an item that are checked out and not back.</summary>
		public static Task<long> UnitsOutAsync(IRepository repository, int companyId, int itemId, CancellationToken cancellationToken) =>
			(from c in repository.GetQueryable<StockCheckout>(c => c.CompanyId == companyId && c.ReturnedDate == null)
			 join p in repository.GetQueryable<StockCheckoutPart>(p => p.ItemId == itemId) on c.Id equals p.CheckoutId
			 select (long)p.Quantity * c.Quantity).SumAsync(cancellationToken);

		public static string UnitsOutMessage(long units) => units == 1 ? "1 unit is checked out. Return it first." : $"{units:N0} units are checked out. Return them first.";

		/// <summary>Locks the rows of the company's items, in id order as the movement does, and says which exist.</summary>
		public static async Task<List<int>> LockItemsAsync(IRepository repository, int companyId, IEnumerable<int> ids, CancellationToken cancellationToken)
		{
			var found = new List<int>();
			foreach (var id in ids.Distinct().Order())
				found.AddRange(await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM stock_item WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken));
			return found;
		}

		/// <summary>The kit of the company, archived or not, with its row locked to the end of the transaction, or null.</summary>
		public static async Task<StockAssembly?> LockAssemblyAsync(IRepository repository, int companyId, int id, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM stock_assembly WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<StockAssembly>(a => a.Id == id && a.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
		}
	}
}
