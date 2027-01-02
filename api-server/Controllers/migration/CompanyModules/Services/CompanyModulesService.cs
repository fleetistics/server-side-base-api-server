using api_server.Inventory;
using api_server.MapIcons;
using api_server.Training;
using db_model.Companies;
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
		/// <summary>Sets the wanted state and gives the module as it is afterwards. ModuleNotFound or ServiceNotAvailable on failure.</summary>
		Task<(ServiceOutcome Outcome, CompanyModuleDto? Module)> SetAsync(int companyId, int userId, string key, bool isOn, CancellationToken cancellationToken);
		Task<CompanyModuleHistoryDto> HistoryAsync(int companyId, int page, CancellationToken cancellationToken);
	}

	public sealed class CompanyModulesService(IRepository repository, ICompanyServicesService services, IServiceAccess access, IMapIconPortalOwner owners, TimeProvider time) : ICompanyModulesService
	{
		private const int PageSize = 20;

		/// <summary>Names of the company's own people only: an order of the operator's staff can switch a module on, and their names stay with the operator.</summary>
		private async Task<Dictionary<int, string>> NamesAsync(int companyId, IEnumerable<int> userIds, CancellationToken cancellationToken)
		{
			var wanted = userIds.Distinct().ToList();
			var ids = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && wanted.Contains(m.UserId)).AsNoTracking().Select(m => m.UserId).ToListAsync(cancellationToken);
			var users = await repository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName })
				.ToListAsync(cancellationToken);
			return users.ToDictionary(u => u.Id, u => TrainingMembers.NameOf(u.DisplayName, u.FirstName, u.LastName));
		}

		public async Task<CompanyModulesDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var (cards, cheaper) = await services.CardsAsync(companyId, cancellationToken);
			var rows = await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken);
			var names = await NamesAsync(companyId, rows.Select(r => r.ChangedByUserId), cancellationToken);
			foreach (var card in cards) Changed(card, rows.FirstOrDefault(r => r.ModuleKey == card.Key), names);
			return new CompanyModulesDto { Modules = cards, Cheaper = cheaper, SeesFullMenu = owners.IsPortalOwner(userId) };
		}

		private static void Changed(CompanyModuleDto card, CompanyModuleEvent? row, IReadOnlyDictionary<int, string> names)
		{
			card.ChangedDate = row?.ChangedDate;
			card.ChangedIsOn = row?.IsOn;
			card.ChangedByName = row == null ? null : names.GetValueOrDefault(row.ChangedByUserId);
		}

		public async Task<(ServiceOutcome Outcome, CompanyModuleDto? Module)> SetAsync(int companyId, int userId, string key, bool isOn, CancellationToken cancellationToken)
		{
			if (ModuleList.Find(key) is not { } module) return (ServiceOutcome.ModuleNotFound, null);
			var outcome = await StockTransactions.RunAsync<ServiceOutcome>(repository, async () =>
			{
				await ServiceLocks.CompanyAsync(repository, companyId, cancellationToken);
				if (isOn && !(await access.ReadAsync(companyId, cancellationToken)).Single(s => s.Key == module.Key).IsAvailable) return (ServiceOutcome.ServiceNotAvailable, false);
				var latest = await repository.GetQueryable<CompanyModuleEvent>(e => e.CompanyId == companyId && e.ModuleKey == module.Key).AsNoTracking()
					.OrderByDescending(e => e.Id).FirstOrDefaultAsync(cancellationToken);
				if ((latest?.IsOn ?? true) == isOn) return (ServiceOutcome.Done, false);
				repository.Create(new CompanyModuleEvent { CompanyId = companyId, ModuleKey = module.Key, IsOn = isOn, ChangedByUserId = userId, ChangedDate = time.GetUtcNow().UtcDateTime });
				await repository.SaveAsync(cancellationToken);
				return (ServiceOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			if (outcome != ServiceOutcome.Done) return (outcome, null);
			return (outcome, (await GetAsync(companyId, userId, cancellationToken)).Modules.Single(m => m.Key == module.Key));
		}

		public async Task<CompanyModuleHistoryDto> HistoryAsync(int companyId, int page, CancellationToken cancellationToken)
		{
			var events = repository.GetQueryable<CompanyModuleEvent>(e => e.CompanyId == companyId).AsNoTracking();
			var total = await events.CountAsync(cancellationToken);
			var rows = await events.OrderByDescending(e => e.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			var names = await NamesAsync(companyId, rows.Select(r => r.ChangedByUserId), cancellationToken);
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
