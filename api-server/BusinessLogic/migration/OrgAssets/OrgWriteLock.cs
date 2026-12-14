using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.OrgAssets
{
	/// <summary>
	/// The one way to write the organization tables of a company (units, assignments and the branch of an asset; step 7's transfers, loans and returns use it too). It lives in the OrgAssets mixed area because OrgStructure and Assets both write under it: a transaction inside the execution
	/// strategy (which may run the block again, hence the cleared tracker) that first takes the company's advisory lock. Two writes of one company run one after the
	/// other and the second reads what the first committed (READ COMMITTED, reads made after the lock). Other companies are not affected. Reads take no lock.
	/// </summary>
	internal static class OrgWriteLock
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): this area. The second key is the company id.</summary>
		private const int LockClass = 0x4F524755; // "ORGU"

		/// <summary>Runs <paramref name="work"/> under the lock; the transaction is committed only when it returns true (otherwise it is rolled back).</summary>
		public static async Task RunAsync(IRepository repository, int companyId, Func<Task<bool>> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// Held until commit or rollback.
				await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				if (await work()) await transaction.CommitAsync(cancellationToken);
			});
		}
	}
}
