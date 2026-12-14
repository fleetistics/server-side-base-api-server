using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	/// <summary>
	/// Runs a block of changes as one transaction. The context retries transient failures, and a retrying execution strategy refuses a
	/// transaction started by hand, so the transaction has to run as the body of the strategy, which may run it again: the block must start
	/// from the database (a fresh query), never from entities loaded before it.
	/// </summary>
	internal static class MapIconTransaction
	{
		public static Task<T> RunAsync<T>(DbContext db, Func<CancellationToken, Task<T>> body, CancellationToken cancellationToken) =>
			db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var result = await body(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				return result;
			});
	}
}
