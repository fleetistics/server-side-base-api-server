using db_model.Inventory;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	/// <summary>One change of an item's quantity: positive adds, negative removes, never zero.</summary>
	public sealed record StockMove(int ItemId, int Change, short TypeId, string Source, string? Reference = null, string? Note = null);

	/// <summary>Done: the new quantity of every item. NotEnoughStock and ItemNotAdjustable: the item refused and what it has.</summary>
	public sealed record StockMoveResult(StockOutcome Outcome, int ItemId = 0, int OnHand = 0, IReadOnlyDictionary<int, int>? Quantities = null);

	/// <summary>The only way a quantity changes.</summary>
	public interface IStockMovementService
	{
		/// <summary>
		/// Needs an open transaction, and no unsaved changes to the items. The item rows are locked in id order, everything is checked, and only then the
		/// movements are written and the quantities set. When anything is refused nothing is written.
		/// </summary>
		Task<StockMoveResult> MoveAsync(int companyId, int userId, IReadOnlyList<StockMove> moves, CancellationToken cancellationToken);
	}

	public sealed class StockMovementService(IRepository repository, TimeProvider time) : IStockMovementService
	{
		public async Task<StockMoveResult> MoveAsync(int companyId, int userId, IReadOnlyList<StockMove> moves, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("A stock movement needs a transaction.");
			if (moves.Any(m => m.Change == 0)) throw new ArgumentException("A movement changes something.", nameof(moves));

			var items = new Dictionary<int, StockItem>();
			foreach (var id in moves.Select(m => m.ItemId).Distinct().Order())
			{
				var locked = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM stock_item WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				if (locked.Count == 0) return new(StockOutcome.StockItemNotFound, id);
				var item = await repository.GetQueryable<StockItem>(i => i.Id == id).SingleAsync(cancellationToken);
				// An instance read before the lock may be old.
				await db.Entry(item).ReloadAsync(cancellationToken);
				items[id] = item;
			}

			var quantities = items.ToDictionary(i => i.Key, i => i.Value.Quantity ?? 0);
			var movements = new List<StockMovement>(moves.Count);
			var now = time.GetUtcNow().UtcDateTime;
			foreach (var move in moves)
			{
				var item = items[move.ItemId];
				if (item.ArchivedDate != null || item.Quantity == null) return new(StockOutcome.ItemNotAdjustable, item.Id);
				var before = quantities[item.Id];
				var after = (long)before + move.Change;
				if (after < 0) return new(StockOutcome.NotEnoughStock, item.Id, before);
				if (after > StockLimits.Quantity) return new(StockOutcome.Invalid, item.Id, before);
				quantities[item.Id] = (int)after;
				movements.Add(new StockMovement
				{
					CompanyId = companyId, ItemId = item.Id, Change = move.Change, Before = before, After = (int)after, TypeId = move.TypeId,
					Source = move.Source, Reference = move.Reference, Note = move.Note, UserId = userId, Date = now,
				});
			}

			foreach (var movement in movements) repository.Create(movement);
			foreach (var item in items.Values)
			{
				item.Quantity = quantities[item.Id];
				// Out of Service marks the whole item only when no unit is left.
				if (item.Quantity == 0 && item.StateId != StockItemState.OutOfService && moves.Any(m => m.ItemId == item.Id && m.TypeId == StockMovementType.OutOfService))
				{
					item.StateId = StockItemState.OutOfService;
					item.Version++;
				}
			}
			await repository.SaveAsync(cancellationToken);
			return new(StockOutcome.Done, Quantities: quantities);
		}
	}
}
