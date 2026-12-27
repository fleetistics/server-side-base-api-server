using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	/// <summary>
	/// The advisory lock of a company's geofences. Zone writes wait for it; the detector skips a company whose lock is taken (another server is checking it, or a
	/// zone is being saved). So a write never interleaves with a check.
	/// </summary>
	internal static class GeofenceCompanyLock
	{
		private const int LockClass = 0x47454F46; // "GEOF"

		/// <summary>
		/// Runs <paramref name="work"/> in a transaction that holds the lock, inside the execution strategy (which may run it again, hence the cleared tracker).
		/// With <paramref name="wait"/> false it does nothing and returns false when the lock is taken. Committed when <paramref name="work"/> returns true.
		/// </summary>
		public static async Task<bool> RunAsync(IRepository repository, int companyId, bool wait, Func<Task<bool>> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			var ran = false;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				if (wait)
					await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				else if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({LockClass}, {companyId}) AS \"Value\"").SingleAsync(cancellationToken))
					return;
				ran = true;
				if (await work()) await transaction.CommitAsync(cancellationToken);
			});
			return ran;
		}
	}
}
