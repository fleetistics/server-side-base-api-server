using db_model.Assets;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Assets
{
	public enum AccessoryOutcome
	{
		Done,
		/// <summary>Another save of the catalog got in between (a unique name collided). 409 <c>AccessoryCatalogChanged</c>: reload.</summary>
		Changed,
	}

	public sealed record AccessoryResult<T>(AccessoryOutcome Outcome, T? Value = default)
	{
		public static AccessoryResult<T> Ok(T value) => new(AccessoryOutcome.Done, value);
		public static AccessoryResult<T> Fail(AccessoryOutcome outcome) => new(outcome);
	}

	public interface IAssetAccessoriesService
	{
		/// <summary>The company's catalog, or the defaults until it has saved one. Writes nothing.</summary>
		Task<AccessoryCatalogDto> GetAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>Replaces the catalog (names cleaned) and marks it customised; an empty list stays empty. Changed when a concurrent save collided.</summary>
		Task<AccessoryResult<AccessoryCatalogDto>> PutAsync(int companyId, IReadOnlyCollection<string> names, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The company's accessory catalog. Defaults live in code and are shown until the first save; the marker row (<see cref="AccessoryCatalogState"/>) is what lets a company keep an empty catalog.
	/// A save deletes the company's items and inserts the new ones in one transaction. No advisory lock: two simultaneous saves race on the unique name index, and the loser answers Changed.
	/// </summary>
	public sealed class AssetAccessoriesService : IAssetAccessoriesService
	{
		private readonly IRepository mRepository;

		public AssetAccessoriesService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<AccessoryCatalogDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var customized = await mRepository.GetQueryable<AccessoryCatalogState>(s => s.CompanyId == companyId).AsNoTracking().AnyAsync(cancellationToken);
			var names = customized
				? await mRepository.GetQueryable<AccessoryCatalogItem>(i => i.CompanyId == companyId).AsNoTracking().OrderBy(i => i.Id).Select(i => i.Name).ToListAsync(cancellationToken)
				: AssetAccessoryDefaults.Names.ToList();
			return new AccessoryCatalogDto { Names = names, DefaultNames = AssetAccessoryDefaults.Names.ToList(), IsCustomized = customized };
		}

		public async Task<AccessoryResult<AccessoryCatalogDto>> PutAsync(int companyId, IReadOnlyCollection<string> names, CancellationToken cancellationToken)
		{
			var clean = AssetRules.CleanNames(names);
			var db = mRepository.DbContext;
			try
			{
				// The block may run again (execution strategy), hence the cleared tracker. The set-based delete comes first because the unique name index is not deferrable
				// and EF does not promise delete-before-insert inside one batch.
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					await mRepository.GetQueryable<AccessoryCatalogItem>(i => i.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
					if (!await mRepository.GetQueryable<AccessoryCatalogState>(s => s.CompanyId == companyId).AnyAsync(cancellationToken))
					{
						mRepository.Create(new AccessoryCatalogState { CompanyId = companyId, CustomizedDate = DateTime.UtcNow });
					}
					foreach (var name in clean) mRepository.Create(new AccessoryCatalogItem { CompanyId = companyId, Name = name });
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.DeadlockDetected })
			{
				db.ChangeTracker.Clear();
				return AccessoryResult<AccessoryCatalogDto>.Fail(AccessoryOutcome.Changed);
			}
			return AccessoryResult<AccessoryCatalogDto>.Ok(await GetAsync(companyId, cancellationToken));
		}
	}
}
