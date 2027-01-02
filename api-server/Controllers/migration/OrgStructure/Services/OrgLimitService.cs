using api_server.AccountManagement;
using api_server.OrgAccess;
using api_server.OrgAssets;
using db_model.Assets;
using db_model.AuditLogs;
using db_model.Companies;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.OrgStructure
{
	public enum OrgLimitOutcome { Done, NotAllowed, NumbersChanged }

	public interface IOrgLimitService
	{
		Task<OrgAccessDto> AccessAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>The figures of the window and one page of people: those who would see less, or with <paramref name="noLevel"/> those without a level. Null when the caller may not change the organization.</summary>
		Task<OrgLimitPreviewDto?> PreviewAsync(int companyId, int userId, bool noLevel, int page, CancellationToken cancellationToken);

		Task<OrgLimitOutcome> SaveAsync(int companyId, int userId, int sessionId, OrgLimitSaveDto request, CancellationToken cancellationToken);
	}

	/// <summary>The switch "Limit people to their level" of a company.</summary>
	public sealed class OrgLimitService(IRepository repository, IOrgAccessService access, IOrgStructureRights rights, IOrgAssetsService orgAssets, IConfiguration configuration, TimeProvider time) : IOrgLimitService
	{
		private const int PageSize = 25;

		private sealed record Person(int UserId, string Name, int? UnitId, bool Limited);

		public async Task<OrgAccessDto> AccessAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var on = await IsOnAsync(companyId, cancellationToken);
			var canChange = await rights.CanChangeAsync(companyId, userId, cancellationToken);
			return new OrgAccessDto
			{
				CanChange = canChange,
				LimitToLevel = on,
				IsLimited = !(await access.ReachAsync(companyId, userId, cancellationToken)).IsAll,
				NoLevelCount = on && canChange ? (await PeopleAsync(companyId, cancellationToken)).Count(p => p.UnitId == null) : null,
			};
		}

		public async Task<OrgLimitPreviewDto?> PreviewAsync(int companyId, int userId, bool noLevel, int page, CancellationToken cancellationToken)
		{
			if (!await rights.CanChangeAsync(companyId, userId, cancellationToken)) return null;
			var people = await PeopleAsync(companyId, cancellationToken);
			var asked = people.Where(p => noLevel ? p.UnitId == null : p.Limited).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.UserId).ToList();
			var units = await repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking().Select(u => new { u.Id, u.Name, u.OrgUnitLevelId }).ToDictionaryAsync(u => u.Id, cancellationToken);
			var levels = await repository.GetQueryable<OrgUnitLevel>(l => l.Id > 0).AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken);
			return new OrgLimitPreviewDto
			{
				LimitedCount = people.Count(p => p.Limited),
				NoLevelCount = people.Count(p => p.UnitId == null),
				NoPlaceCount = await NoPlaceAsync(companyId, cancellationToken),
				People = asked.Skip((Math.Clamp(page, 1, 100_000) - 1) * PageSize).Take(PageSize)
					.Select(p => new OrgLimitPersonDto { UserId = p.UserId, Name = p.Name, Level = p.UnitId is { } unit && units.TryGetValue(unit, out var u) ? $"{u.Name} ({levels.GetValueOrDefault(u.OrgUnitLevelId)})" : null })
					.ToList(),
				Total = asked.Count,
				PageSize = PageSize,
			};
		}

		public async Task<OrgLimitOutcome> SaveAsync(int companyId, int userId, int sessionId, OrgLimitSaveDto request, CancellationToken cancellationToken)
		{
			var outcome = OrgLimitOutcome.Done;
			var on = request.LimitToLevel!.Value;
			await orgAssets.RunUnderOrgLockAsync(companyId, async () =>
			{
				outcome = OrgLimitOutcome.Done;
				if (!await rights.CanChangeAsync(companyId, userId, cancellationToken)) { outcome = OrgLimitOutcome.NotAllowed; return false; }
				var row = await repository.GetQueryable<OrgSettings>(s => s.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
				if ((row?.LimitToLevel ?? false) == on) return false;
				var people = await PeopleAsync(companyId, cancellationToken);
				var limited = people.Count(p => p.Limited);
				var noLevel = people.Count(p => p.UnitId == null);
				var noPlace = await NoPlaceAsync(companyId, cancellationToken);
				// Nobody turns it on by a number that is no longer true.
				if (on && (limited != request.LimitedCount || noLevel != request.NoLevelCount || noPlace != request.NoPlaceCount)) { outcome = OrgLimitOutcome.NumbersChanged; return false; }

				var now = time.GetUtcNow().UtcDateTime;
				if (row == null) repository.Create(row = new OrgSettings { CompanyId = companyId });
				row.LimitToLevel = on;
				row.ChangedByUserId = userId;
				row.ChangedAt = now;
				PaymentSettings.Audit(repository, userId, companyId, sessionId, now, AuditActionTypeSeed.OrgLimitChanged,
					on ? $"Limit people to their level turned on: {limited} see less, {noLevel} without a level see everything" : "Limit people to their level turned off",
					new { on, limited, noLevel, noPlace });
				await repository.SaveAsync(cancellationToken);
				return true;
			}, cancellationToken);
			return outcome;
		}

		private Task<bool> IsOnAsync(int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<OrgSettings>(s => s.CompanyId == companyId).AsNoTracking().Select(s => s.LimitToLevel).FirstOrDefaultAsync(cancellationToken);

		/// <summary>The active members, with their main unit and whether the switch would limit them: an assignment, none of them at Corporate, and not a super user.</summary>
		private async Task<List<Person>> PeopleAsync(int companyId, CancellationToken cancellationToken)
		{
			var members = await (
				from m in repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
				join u in repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on m.UserId equals u.Id
				select new { u.Id, u.DisplayName }).ToListAsync(cancellationToken);
			var rows = (await (
				from a in repository.GetQueryable<User2OrgUnit>(a => a.CompanyId == companyId).AsNoTracking()
				join u in repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on a.OrgUnitId equals u.Id
				select new { a.UserId, a.OrgUnitId, a.IsMain, u.OrgUnitLevelId }).ToListAsync(cancellationToken)).ToLookup(a => a.UserId);
			var superUsers = configuration.GetSection(Controllers.Menu.Services.MenuService.SuperUserIdsKey).Get<int[]>() ?? [];
			return members.Select(m =>
			{
				var own = rows[m.Id].ToList();
				var limited = own.Count > 0 && own.All(a => a.OrgUnitLevelId != OrgUnitLevel.Corporate) && !superUsers.Contains(m.Id);
				return new Person(m.Id, m.DisplayName ?? "", own.Count == 0 ? null : own.FirstOrDefault(a => a.IsMain)?.OrgUnitId ?? own[0].OrgUnitId, limited);
			}).ToList();
		}

		private Task<int> NoPlaceAsync(int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.OrgUnitId == null && a.StatusId != AssetStatus.Sold).AsNoTracking().CountAsync(cancellationToken);
	}
}
