using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.RoleGuards
{
	/// <summary>A company that has an active Administrator keeps one. Every change that could end that runs through <see cref="GuardAsync"/>.</summary>
	public static class LastAdministrator
	{
		/// <summary>The system role of this name.</summary>
		public const string RoleName = "Administrator";

		public const string Code = "LastAdministrator";

		public const string Message = "At least one active Administrator is required. Make someone else an Administrator first.";

		/// <summary>First key of pg_advisory_xact_lock(key1, key2): changes of a company's roles and members. The second key is the company id.</summary>
		private const int LockClass = 0x41444D4E; // "ADMN"

		/// <summary>
		/// Runs <paramref name="change"/> (which loads and saves what it changes) in one transaction under the company's lock, and rolls it back when the
		/// company had an active Administrator before and has none after. The block may run again (connection retry), hence the cleared tracker.
		/// </summary>
		public static Task<(bool Refused, T Result)> GuardAsync<T>(IRepository repository, int companyId, Func<Task<T>> change, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);

				var had = await AnyActiveAsync(repository, companyId, cancellationToken);
				var result = await change();
				if (had && !await AnyActiveAsync(repository, companyId, cancellationToken))
				{
					await transaction.RollbackAsync(cancellationToken);
					db.ChangeTracker.Clear();
					return (true, result);
				}
				await transaction.CommitAsync(cancellationToken);
				return (false, result);
			});
		}

		/// <summary>Active: a membership Active or WithOtherCompany, of a user who is neither suspended nor archived.</summary>
		private static Task<bool> AnyActiveAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			(from m in repository.GetQueryable<User2Company>(m => m.CompanyId == companyId
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
			 join r in repository.GetQueryable<PermissionRole>(r => r.CompanyId == null && r.Name == RoleName) on m.PermissionRoleId equals r.Id
			 join u in repository.GetQueryable<User>(u => u.StatusId != UserStatus.Suspended && u.StatusId != UserStatus.Archived) on m.UserId equals u.Id
			 select m.UserId).AnyAsync(cancellationToken);
	}
}
