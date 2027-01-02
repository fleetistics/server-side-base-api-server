using api_server.AiCore;
using api_server.Controllers.Fleet.Services;
using db_model.AiAssistance;
using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api_server.AiAgent
{
	public interface IAgentDataService
	{
		/// <summary>The data the calculations read, for one company only (never another company's rows) and of the caller's organization level.</summary>
		Task<AgentData> LoadAsync(int companyId, int userId, CancellationToken cancellationToken, bool vehicles = true, bool team = true);
		/// <summary>The names of vehicles and colleagues, for the masker when that data itself is not read: the typed question may name them.</summary>
		Task<(IReadOnlyList<(int Id, string Name)> Vehicles, IReadOnlyList<(int Id, string Name)> Members)> NamesAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>The fuel price the company uses: its own setting or the default.</summary>
		Task<decimal> FuelPriceAsync(int companyId, CancellationToken cancellationToken);
	}

	/// <summary>Reads vehicles (readings from <c>FuelEconomyService</c>, activity and warnings from the map state) and the team (members, join requests, latest sign-ins).</summary>
	public sealed class AgentDataService : IAgentDataService
	{
		public AgentDataService(IRepository repository, IFuelEconomyService fuel, IOptions<AiOptions> options, TimeProvider clock,
			api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mFuel = fuel;
			mOptions = options.Value.Agent;
			mClock = clock;
		}

		public async Task<decimal> FuelPriceAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<AiCompanySetting>(s => s.CompanyId == companyId).AsNoTracking().Select(s => s.FuelPricePerGallon).SingleOrDefaultAsync(cancellationToken)
				?? mOptions.DefaultFuelPricePerGallon;

		public async Task<(IReadOnlyList<(int Id, string Name)> Vehicles, IReadOnlyList<(int Id, string Name)> Members)> NamesAsync(int companyId, CancellationToken cancellationToken)
		{
			var devices = await mRepository.GetQueryable<GpsDevice>(d => d.CompanyId == companyId && d.StatusId == GpsDeviceStatus.Active).AsNoTracking()
				.Select(d => new { d.Id, d.Name, d.SerialNumber }).ToListAsync(cancellationToken);
			// Every name, whatever the caller's level: this is what is masked, never what is answered.
			var (members, _) = await loadTeamAsync(companyId, null, cancellationToken);
			return (devices.Select(d => (d.Id, VehicleName(d.Name, d.SerialNumber))).ToList(), members.Select(m => (m.UserId, m.Name)).ToList());
		}

		public async Task<AgentData> LoadAsync(int companyId, int userId, CancellationToken cancellationToken, bool vehicles = true, bool team = true)
		{
			var now = mClock.GetUtcNow().UtcDateTime;
			var price = await FuelPriceAsync(companyId, cancellationToken);
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			IReadOnlyList<AgentVehicle> fleet = vehicles ? await loadVehiclesAsync(companyId, reach, now, cancellationToken) : [];
			var (members, pending) = team ? await loadTeamAsync(companyId, reach, cancellationToken) : ([], 0);
			return new AgentData(now, price, mOptions.FuelPeriodDays, mOptions.InactiveAfterDays, mOptions.IdleReductionShare, fleet, members, pending);
		}

		private async Task<IReadOnlyList<AgentVehicle>> loadVehiclesAsync(int companyId, api_server.OrgAccess.OrgReach reach, DateTime now, CancellationToken cancellationToken)
		{
			var active = mRepository.GetQueryable<GpsDevice>(d => d.CompanyId == companyId && d.StatusId == GpsDeviceStatus.Active);
			if (!reach.IsAll)
			{
				var seen = mAccess.DeviceIds(reach);
				active = active.Where(d => seen.Contains(d.Id));
			}
			var devices = await active.AsNoTracking()
				.Select(d => new { d.Id, d.Name, d.SerialNumber }).ToListAsync(cancellationToken);
			if (devices.Count == 0) return [];
			var ids = devices.Select(d => d.Id).ToList();
			var states = await mRepository.GetQueryable<GpsDeviceMapState>(s => s.CompanyId == companyId && ids.Contains(s.GpsDeviceId)).AsNoTracking()
				.Select(s => new { s.GpsDeviceId, s.ActivityStatusId, s.WarningFlags, s.LatestUpdate }).ToDictionaryAsync(s => s.GpsDeviceId, cancellationToken);
			var to = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
			var economy = (await mFuel.CalculateAsync(ids, to.AddDays(-Math.Max(1, mOptions.FuelPeriodDays)), to, cancellationToken)).ToDictionary(e => e.GpsDeviceId);
			var offlineBefore = now.AddHours(-Math.Max(1, mOptions.OfflineAfterHours));

			return devices.Select(d =>
			{
				states.TryGetValue(d.Id, out var state);
				economy.TryGetValue(d.Id, out var eco);
				var hasFuel = eco is { Coverage: not FuelEconomyCoverage.None, FuelLitres: not null };
				return new AgentVehicle(d.Id, VehicleName(d.Name, d.SerialNumber),
					state != null && state.ActivityStatusId == GpsDeviceActivityStatus.Idle,
					state != null && state.WarningFlags.HasFlag(GpsDeviceWarning.EngineFault),
					state != null && state.WarningFlags.HasFlag(GpsDeviceWarning.LowBattery),
					state != null && state.LatestUpdate < offlineBefore,
					hasFuel ? eco!.FuelLitres : null, hasFuel ? eco!.IdleFuelLitres ?? 0 : null,
					eco?.DistanceMetres is { } m ? m / 1000 : null);
			}).ToList();
		}

		private async Task<(IReadOnlyList<AgentMember>, int)> loadTeamAsync(int companyId, api_server.OrgAccess.OrgReach? reach, CancellationToken cancellationToken)
		{
			var memberships = mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.Suspended || m.StatusId == User2CompanyStatus.SuspendedBySiteAdmin));
			if (reach != null) memberships = mAccess.People(reach, memberships, m => (int?)m.UserId);
			var rows = await (
				from m in memberships.AsNoTracking()
				join u in mRepository.GetQueryable<User>().AsNoTracking() on m.UserId equals u.Id
				select new { u.Id, u.DisplayName, u.FirstName, u.LastName, m.StatusId, m.JoinedDate }).ToListAsync(cancellationToken);
			var userIds = rows.Select(r => r.Id).ToList();
			var lastSeen = userIds.Count == 0 ? [] : await mRepository.GetQueryable<UserSession>(s => userIds.Contains(s.UserId)).AsNoTracking()
				.GroupBy(s => s.UserId).Select(g => new { UserId = g.Key, Last = g.Max(s => s.LatestUpdate) }).ToDictionaryAsync(x => x.UserId, x => x.Last, cancellationToken);
			// A person asking to join has no place yet: only for those who see the whole company.
			var pending = reach is { IsAll: false } ? 0 : await mRepository.GetQueryable<UserJoinRequest>(r => r.CompanyId == companyId && r.StatusId == UserJoinRequestStatus.RequestedByUser).AsNoTracking().CountAsync(cancellationToken);
			// A display name that holds an address is not used.
			static string Name(string? display, string? first, string? last)
			{
				var name = string.IsNullOrWhiteSpace(display) ? (first + " " + last).Trim() : display.Trim();
				return name.Length == 0 || name.Contains('@') ? UnnamedMember : name;
			}
			var members = rows.Select(r => new AgentMember(r.Id, Name(r.DisplayName, r.FirstName, r.LastName),
				r.StatusId == User2CompanyStatus.Active, r.StatusId != User2CompanyStatus.Active, r.JoinedDate, lastSeen.TryGetValue(r.Id, out var l) ? l : null)).ToList();
			return (members, pending);
		}

		public const string UnnamedMember = "a team member";

		private static string VehicleName(string? name, string serial) => string.IsNullOrWhiteSpace(name) ? "Vehicle " + serial : name.Trim();

		private readonly IRepository mRepository;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly IFuelEconomyService mFuel;
		private readonly AiAgentOptions mOptions;
		private readonly TimeProvider mClock;
	}
}
