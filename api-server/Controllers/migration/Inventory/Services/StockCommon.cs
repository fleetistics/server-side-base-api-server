using Microsoft.EntityFrameworkCore;
using exs.Database.Commons.Interfaces;

namespace api_server.Inventory
{
	public enum StockOutcome
	{
		Done,
		/// <summary>A value is refused; see the field errors.</summary>
		Invalid,
		StockItemNotFound,
		StockLocationNotFound,
		/// <summary>The item was changed since it was read.</summary>
		ItemChanged,
		NotEnoughStock,
		/// <summary>Archived or a service: it has no quantity to adjust.</summary>
		ItemNotAdjustable,
		/// <summary>Only an item without stock can be archived or become a service.</summary>
		StockLeft,
		/// <summary>Units are checked out, so the item must stay as it can be returned to.</summary>
		UnitsOut,
		/// <summary>Units are on order, so the item must stay as it can receive them.</summary>
		UnitsOnOrder,
		PartNumberTaken,
		ProductAlreadyInStock,
		LocationNameTaken,
		FileNotFound,
		/// <summary>The file is listed but it is gone.</summary>
		FileMissing,
		FileRejected,
		FileStorageUnavailable,
		AssemblyNotFound,
		/// <summary>The kit was changed since it was read.</summary>
		AssemblyChanged,
		AssemblyArchived,
		AssemblyCodeTaken,
		CheckoutNotFound,
		AlreadyReturned,
		/// <summary>The person of a check-out is no longer a member of the company.</summary>
		PersonLeft,
		OrderNotFound,
		/// <summary>The order's status does not allow the step.</summary>
		OrderStatus,
		/// <summary>The order was changed since it was read.</summary>
		OrderChanged,
		/// <summary>The server's total differs from the one the user saw.</summary>
		PricesChanged,
		ItemArchived,
	}

	public sealed record StockResult<T>(StockOutcome Outcome, T? Value = default, IDictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static implicit operator StockResult<T>(StockOutcome outcome) => new(outcome);

		public static StockResult<T> Field(string field, string message, StockOutcome outcome = StockOutcome.Invalid) =>
			new(outcome, default, new Dictionary<string, string[]> { [field] = [message] }, message);
	}

	public static class StockTransactions
	{
		/// <summary>
		/// Runs the work in one transaction, committed when it says so. A run is repeated after a lost connection only while no commit was sent: a commit
		/// whose answer was lost may have happened, and doing it again would count stock twice.
		/// </summary>
		public static Task<T> RunAsync<T>(IRepository repository, Func<Task<(T Result, bool Commit)>> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			var commitSent = false;
			return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				if (commitSent) throw new InvalidOperationException("Unknown whether the change was saved.");
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var (result, commit) = await work();
				if (commit)
				{
					commitSent = true;
					await transaction.CommitAsync(CancellationToken.None);
				}
				return result;
			});
		}
	}
}
