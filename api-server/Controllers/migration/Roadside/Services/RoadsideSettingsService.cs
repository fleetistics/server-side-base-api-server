using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Services.Notifications;
using api_server.Training;
using db_model.Roadside;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Roadside
{
	public enum RoadsideSettingsOutcome { Done, Invalid, SettingsChanged, ProviderNotFound, NameInUse }

	public sealed record RoadsideSettingsResult(RoadsideSettingsOutcome Outcome, Dictionary<string, string[]>? Errors = null, RoadsideProviderDto? Provider = null);

	public interface IRoadsideSettingsService
	{
		Task<RoadsideSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken);
		/// <summary><paramref name="portalUrl"/> is the portal's address as the request shows it, or null.</summary>
		Task<RoadsideSettingsResult> SaveAsync(int companyId, int userId, RoadsideSettingsSaveDto request, string? portalUrl, CancellationToken cancellationToken);
		/// <summary>Adds (<paramref name="id"/> null) or changes a provider.</summary>
		Task<RoadsideSettingsResult> SaveProviderAsync(int companyId, int? id, RoadsideProviderSaveDto request, CancellationToken cancellationToken);
		Task<RoadsideDispatchOptionsDto> DispatchOptionsAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class RoadsideSettingsService(IRepository repository, TimeProvider time) : IRoadsideSettingsService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the saving of roadside settings and providers. The second key is the company id.</summary>
		private const int LockClass = 0x52445353; // "RDSS"

		private IQueryable<RoadsideSettings> Settings(int companyId) => repository.GetQueryable<RoadsideSettings>(s => s.CompanyId == companyId);

		private Task<List<RoadsideProviderDto>> ProvidersAsync(int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<RoadsideProvider>(p => p.CompanyId == companyId).AsNoTracking().OrderBy(p => p.Name).ThenBy(p => p.Id)
				.Select(p => new RoadsideProviderDto { Id = p.Id, Name = p.Name, Phone = p.Phone, IsActive = p.IsActive, IsDefault = p.IsDefault }).ToListAsync(cancellationToken);

		public async Task<RoadsideSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await Settings(companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var members = await TrainingMembers.ListAsync(repository, companyId, cancellationToken);
			var ids = members.Select(m => m.UserId).ToHashSet();
			var people = await repository.GetQueryable<RoadsideSettingsPerson>(p => p.CompanyId == companyId).AsNoTracking().OrderBy(p => p.UserId).ToListAsync(cancellationToken);
			List<int> Chosen(short kind) => people.Where(p => p.KindId == kind && ids.Contains(p.UserId)).Select(p => p.UserId).ToList();
			string? changedBy = null;
			if (row != null)
			{
				var user = await repository.GetQueryable<User>(u => u.Id == row.ChangedByUserId).AsNoTracking().Select(u => new { u.DisplayName, u.FirstName, u.LastName })
					.SingleOrDefaultAsync(cancellationToken);
				changedBy = user == null ? null : TrainingMembers.NameOf(user.DisplayName, user.FirstName, user.LastName);
			}
			return new RoadsideSettingsDto
			{
				NotifyOn = row?.NotifyOn ?? false, RemindOn = row?.RemindOn ?? false, RemindMinutes = row?.RemindMinutes ?? RoadsideSettingsDefaults.RemindMinutes,
				CreateWorkOrder = row?.CreateWorkOrder ?? RoadsideSettingsDefaults.CreateWorkOrder,
				NotifyUserIds = Chosen(RoadsideNoticeKind.Created), RemindUserIds = Chosen(RoadsideNoticeKind.Reminder),
				Members = members.Select(m => new RoadsideMemberDto { Id = m.UserId, Name = m.Name, HasEmail = UserEmailDestinationResolver.IsBareAddress(m.Email?.Trim()) })
					.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Id).ToList(),
				Providers = await ProvidersAsync(companyId, cancellationToken),
				Version = row == null ? "" : WorkOrderRules.Version(row.LatestUpdate),
				ChangedDate = row?.ChangedDate, ChangedByName = changedBy,
			};
		}

		public async Task<RoadsideSettingsResult> SaveAsync(int companyId, int userId, RoadsideSettingsSaveDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var notify = (request.NotifyUserIds ?? []).Distinct().ToList();
			var remind = (request.RemindUserIds ?? []).Distinct().ToList();
			var members = (await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).Select(m => m.UserId).ToHashSet();
			if (notify.Any(id => !members.Contains(id))) errors["NotifyUserIds"] = ["Choose members of your company."];
			else if (request.NotifyOn && notify.Count == 0) errors["NotifyUserIds"] = ["Choose who gets the email."];
			if (remind.Any(id => !members.Contains(id))) errors["RemindUserIds"] = ["Choose members of your company."];
			else if (request.RemindOn && remind.Count == 0) errors["RemindUserIds"] = ["Choose who gets the reminder."];
			if (request.RemindMinutes is not int minutes || minutes < 1 || minutes > RoadsideSettingsDefaults.MaxRemindMinutes)
				errors["RemindMinutes"] = [$"From 1 to {RoadsideSettingsDefaults.MaxRemindMinutes} minutes."];
			if (errors.Count > 0) return new(RoadsideSettingsOutcome.Invalid, errors);

			return await StockTransactions.RunAsync<RoadsideSettingsResult>(repository, async () =>
			{
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var row = await Settings(companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if ((row == null ? "" : WorkOrderRules.Version(row.LatestUpdate)) != (request.Version?.Trim() ?? "")) return (new(RoadsideSettingsOutcome.SettingsChanged), false);
				var url = portalUrl ?? row?.PortalUrl;
				if (url == null)
				{
					var refused = new Dictionary<string, string[]>();
					const string why = "Emails cannot be turned on: the portal's address, which their links need, is not known.";
					if (request.NotifyOn) refused["NotifyOn"] = [why];
					if (request.RemindOn) refused["RemindOn"] = [why];
					if (refused.Count > 0) return (new(RoadsideSettingsOutcome.Invalid, refused), false);
				}
				if (row == null)
				{
					row = new RoadsideSettings { CompanyId = companyId };
					repository.Create(row);
				}
				row.NotifyOn = request.NotifyOn;
				row.RemindOn = request.RemindOn;
				row.RemindMinutes = (short)request.RemindMinutes!.Value;
				row.CreateWorkOrder = request.CreateWorkOrder;
				row.PortalUrl = url;
				// Always changed, so that a change of the people alone also gives a new version.
				row.ChangedDate = time.GetUtcNow().UtcDateTime;
				row.ChangedByUserId = userId;
				await repository.GetQueryable<RoadsideSettingsPerson>(p => p.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
				foreach (var id in notify) repository.Create(new RoadsideSettingsPerson { CompanyId = companyId, UserId = id, KindId = RoadsideNoticeKind.Created });
				foreach (var id in remind) repository.Create(new RoadsideSettingsPerson { CompanyId = companyId, UserId = id, KindId = RoadsideNoticeKind.Reminder });
				await repository.SaveAsync(cancellationToken);
				return (new(RoadsideSettingsOutcome.Done), true);
			}, cancellationToken);
		}

		public async Task<RoadsideSettingsResult> SaveProviderAsync(int companyId, int? id, RoadsideProviderSaveDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var name = request.Name?.Trim();
			var phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
			if (string.IsNullOrEmpty(name)) errors["Name"] = ["Enter the name."];
			else if (name.Length > RoadsideLimits.Provider) errors["Name"] = [$"At most {RoadsideLimits.Provider} characters."];
			if (phone?.Length > RoadsideLimits.Phone) errors["Phone"] = [$"At most {RoadsideLimits.Phone} characters."];
			if (errors.Count > 0) return new(RoadsideSettingsOutcome.Invalid, errors);

			try
			{
				return await StockTransactions.RunAsync<RoadsideSettingsResult>(repository, async () =>
				{
					await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
					var providers = repository.GetQueryable<RoadsideProvider>(p => p.CompanyId == companyId);
					RoadsideProvider row;
					if (id is { } known)
					{
						var found = await providers.Where(p => p.Id == known).AsTracking().SingleOrDefaultAsync(cancellationToken);
						if (found == null) return (new(RoadsideSettingsOutcome.ProviderNotFound), false);
						row = found;
					}
					else
					{
						row = new RoadsideProvider { CompanyId = companyId };
					}
					var own = id ?? 0;
					// The column compares without regard to case.
					if (await providers.Where(p => p.Name == name && p.Id != own).AnyAsync(cancellationToken)) return (new(RoadsideSettingsOutcome.NameInUse), false);
					var isDefault = request.IsDefault && request.IsActive;
					// Before this one is saved: there is never a second default.
					if (isDefault) await providers.Where(p => p.IsDefault && p.Id != own).ExecuteUpdateAsync(set => set.SetProperty(p => p.IsDefault, false), cancellationToken);
					row.Name = name!;
					row.Phone = phone;
					row.IsActive = request.IsActive;
					row.IsDefault = isDefault;
					if (id == null) repository.Create(row);
					await repository.SaveAsync(cancellationToken);
					return (new(RoadsideSettingsOutcome.Done, Provider: new RoadsideProviderDto { Id = row.Id, Name = row.Name, Phone = row.Phone, IsActive = row.IsActive, IsDefault = row.IsDefault }), true);
				}, cancellationToken);
			}
			catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				repository.DbContext.ChangeTracker.Clear();
				return new(RoadsideSettingsOutcome.NameInUse);
			}
		}

		public async Task<RoadsideDispatchOptionsDto> DispatchOptionsAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await Settings(companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			return new RoadsideDispatchOptionsDto
			{
				CreateWorkOrder = row?.CreateWorkOrder ?? RoadsideSettingsDefaults.CreateWorkOrder,
				Providers = (await ProvidersAsync(companyId, cancellationToken)).Where(p => p.IsActive)
					.Select(p => new RoadsideProviderOptionDto { Name = p.Name, Phone = p.Phone, IsDefault = p.IsDefault }).ToList(),
			};
		}
	}
}
