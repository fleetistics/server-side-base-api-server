using api_server.Inventory;
using api_server.MapIcons;
using api_server.Training;
using db_model.CompanyModules;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyModules
{
	internal static class CompanyModuleStates
	{
		/// <summary>The latest row of each module of the company that was ever switched: its state.</summary>
		public static Task<List<CompanyModuleEvent>> LatestAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var events = repository.GetQueryable<CompanyModuleEvent>(e => e.CompanyId == companyId);
			var latest = events.GroupBy(e => e.ModuleKey).Select(g => g.Max(e => e.Id));
			return events.Where(e => latest.Contains(e.Id)).AsNoTracking().ToListAsync(cancellationToken);
		}
	}

	public interface ICompanyModulesService
	{
		Task<CompanyModulesDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Sets the wanted state and gives the module as it is afterwards; null when there is no such module.</summary>
		Task<CompanyModuleDto?> SetAsync(int companyId, int userId, string key, bool isOn, CancellationToken cancellationToken);
		Task<CompanyModuleHistoryDto> HistoryAsync(int companyId, int page, CancellationToken cancellationToken);
	}

	public sealed class CompanyModulesService(IRepository repository, IMapIconPortalOwner owners, TimeProvider time) : ICompanyModulesService
	{
		private const int PageSize = 20;
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the switching of modules. The second key is the company id.</summary>
		private const int LockClass = 0x4D4F4455; // "MODU"

		private async Task<Dictionary<int, string>> NamesAsync(IEnumerable<int> userIds, CancellationToken cancellationToken)
		{
			var ids = userIds.Distinct().ToList();
			var users = await repository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName })
				.ToListAsync(cancellationToken);
			return users.ToDictionary(u => u.Id, u => TrainingMembers.NameOf(u.DisplayName, u.FirstName, u.LastName));
		}

		private static CompanyModuleDto ToDto(PortalModule module, CompanyModuleEvent? row, IReadOnlyDictionary<int, string> names) => new()
		{
			Key = module.Key, IsOn = row?.IsOn ?? true, ChangedDate = row?.ChangedDate, ChangedByName = row == null ? null : names.GetValueOrDefault(row.ChangedByUserId),
		};

		public async Task<CompanyModulesDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var rows = await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken);
			var names = await NamesAsync(rows.Select(r => r.ChangedByUserId), cancellationToken);
			return new CompanyModulesDto
			{
				Modules = ModuleList.All.Select(m => ToDto(m, rows.FirstOrDefault(r => r.ModuleKey == m.Key), names)).ToList(),
				SeesFullMenu = owners.IsPortalOwner(userId),
			};
		}

		public async Task<CompanyModuleDto?> SetAsync(int companyId, int userId, string key, bool isOn, CancellationToken cancellationToken)
		{
			if (ModuleList.Find(key) is not { } module) return null;
			var row = await StockTransactions.RunAsync<CompanyModuleEvent?>(repository, async () =>
			{
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var latest = await repository.GetQueryable<CompanyModuleEvent>(e => e.CompanyId == companyId && e.ModuleKey == module.Key).AsNoTracking()
					.OrderByDescending(e => e.Id).FirstOrDefaultAsync(cancellationToken);
				if ((latest?.IsOn ?? true) == isOn) return (latest, false);
				var added = new CompanyModuleEvent { CompanyId = companyId, ModuleKey = module.Key, IsOn = isOn, ChangedByUserId = userId, ChangedDate = time.GetUtcNow().UtcDateTime };
				repository.Create(added);
				await repository.SaveAsync(cancellationToken);
				return (added, true);
			}, cancellationToken);
			return ToDto(module, row, await NamesAsync(row == null ? [] : [row.ChangedByUserId], cancellationToken));
		}

		public async Task<CompanyModuleHistoryDto> HistoryAsync(int companyId, int page, CancellationToken cancellationToken)
		{
			var events = repository.GetQueryable<CompanyModuleEvent>(e => e.CompanyId == companyId).AsNoTracking();
			var total = await events.CountAsync(cancellationToken);
			var rows = await events.OrderByDescending(e => e.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var names = await NamesAsync(rows.Select(r => r.ChangedByUserId), cancellationToken);
			return new CompanyModuleHistoryDto
			{
				Items = rows.Select(r => new CompanyModuleChangeDto
				{
					Id = r.Id, Key = r.ModuleKey, IsOn = r.IsOn, ChangedDate = r.ChangedDate, ChangedByName = names.GetValueOrDefault(r.ChangedByUserId),
				}).ToList(),
				Total = total,
				PageSize = PageSize,
			};
		}
	}
}
