using api_server.AuditLogs;
using api_server.CompanyMap;
using api_server.CompanySettings;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FieldApp
{
	public interface IFieldAppDeviceService
	{
		Task<(CompanyMapAccess Access, List<FieldAppDeviceDto> Devices)> ListAsync(int userId, int companyId, CancellationToken cancellationToken);
		/// <summary>A null track: the phone is not on the company's map.</summary>
		Task<(CompanyMapAccess Access, FieldAppTrackDto? Track)> TrackAsync(int userId, int companyId, int deviceId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The phones on the company's map. Who may see them, which there are and which are hidden come from the map's own code, so this page can never
	/// show more than the map does.
	/// </summary>
	public sealed class FieldAppDeviceService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService orgAccess, TimeProvider time) : IFieldAppDeviceService
	{
		private const int TrackPoints = 2000;

		private async Task<(CompanyMapAccess Access, CompanyMapDeviceSet? Set)> SetAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var access = await CompanyMapDeviceSetReader.CheckAccessAsync(repository, userId, companyId, cancellationToken);
			if (access != CompanyMapAccess.Allowed) return (access, null);
			var members = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(repository, companyId, cancellationToken);
			return (access, await CompanyMapDeviceSetReader.ReadAsync(repository, companyId, members, cancellationToken));
		}

		/// <summary>The people among these that the caller's level has. Null when the caller is not limited.</summary>
		private async Task<HashSet<int>?> SeenAsync(int userId, int companyId, List<int> people, CancellationToken cancellationToken)
		{
			var reach = await orgAccess.ReachAsync(companyId, userId, cancellationToken);
			if (reach.IsAll) return null;
			return await orgAccess.People(reach, repository.GetQueryable<User>(u => people.Contains(u.Id)), u => (int?)u.Id).AsNoTracking().Select(u => u.Id).ToHashSetAsync(cancellationToken);
		}

		public async Task<(CompanyMapAccess Access, List<FieldAppDeviceDto> Devices)> ListAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var (access, set) = await SetAsync(userId, companyId, cancellationToken);
			if (set == null) return (access, []);
			var devices = await repository.GetQueryable<GpsDevice>(d => set.ActiveDeviceIds.Contains(d.Id) && d.ProviderId == GpsDeviceProvider.Mobile).AsNoTracking()
				.Select(d => new { d.Id, d.Name, d.ProviderId }).ToListAsync(cancellationToken);
			var ownerIds = devices.Where(d => set.UserOfDevice.ContainsKey(d.Id)).Select(d => set.UserOfDevice[d.Id]).Distinct().ToList();
			if (await SeenAsync(userId, companyId, ownerIds, cancellationToken) is { } seen)
				devices = devices.Where(d => set.UserOfDevice.TryGetValue(d.Id, out var owner) && seen.Contains(owner)).ToList();
			var names = await repository.GetQueryable<User>(u => ownerIds.Contains(u.Id)).AsNoTracking()
				.ToDictionaryAsync(u => u.Id, u => u.DisplayName ?? (u.FirstName + " " + u.LastName), cancellationToken);
			// Nothing about the position of a hidden phone is even read.
			var shown = devices.Where(d => !set.HiddenDeviceIds.Contains(d.Id)).Select(d => d.Id).ToList();
			var states = await repository.GetQueryable<GpsDeviceMapState>(s => shown.Contains(s.GpsDeviceId) && s.StatusId == GpsDeviceMapStatus.Visible)
				.AsNoTracking().ToDictionaryAsync(s => s.GpsDeviceId, cancellationToken);
			var data = await repository.GetQueryable<GpsDeviceStateData>(s => shown.Contains(s.GpsDeviceId)).AsNoTracking().ToDictionaryAsync(s => s.GpsDeviceId, cancellationToken);

			var rows = devices.Select(d =>
			{
				var row = new FieldAppDeviceDto
				{
					Id = d.Id, Name = d.Name, IsHidden = set.HiddenDeviceIds.Contains(d.Id),
					PersonName = set.UserOfDevice.TryGetValue(d.Id, out var owner) ? names.GetValueOrDefault(owner) ?? "" : "",
				};
				if (row.IsHidden) return row;
				if (states.TryGetValue(d.Id, out var state))
				{
					row.Latitude = state.Location.Y;
					row.Longitude = state.Location.X;
					row.Speed = state.Speed;
					row.Dir = state.Dir;
					row.ActivityStatusId = state.ActivityStatusId;
					row.LatestUpdate = state.LatestUpdate;
				}
				if (data.TryGetValue(d.Id, out var stateData))
				{
					row.LastLocationAt = stateData.LastLocationDeviceDate;
					row.LastCommunicationAt = stateData.LastCommunicationDeviceDate;
					row.BatteryPercent = CompanyMapDetailsService.sensorsOf(DeviceStateData.Parse(stateData.Data), d.ProviderId)?.PhoneBatteryPercent?.Value;
				}
				return row;
			}).OrderBy(r => r.PersonName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Id).ToList();
			return (access, rows);
		}

		public async Task<(CompanyMapAccess Access, FieldAppTrackDto? Track)> TrackAsync(int userId, int companyId, int deviceId, CancellationToken cancellationToken)
		{
			var (access, set) = await SetAsync(userId, companyId, cancellationToken);
			if (set == null || !set.ActiveDeviceIds.Contains(deviceId)
				|| !await repository.GetQueryable<GpsDevice>(d => d.Id == deviceId && d.ProviderId == GpsDeviceProvider.Mobile).AnyAsync(cancellationToken))
				return (access, null);
			var known = set.UserOfDevice.TryGetValue(deviceId, out var person);
			if (await SeenAsync(userId, companyId, known ? [person] : [], cancellationToken) is { } seen && !(known && seen.Contains(person))) return (access, null);
			if (set.HiddenDeviceIds.Contains(deviceId)) return (access, new FieldAppTrackDto { IsHidden = true });

			var zone = AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));
			var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
			var since = AuditLogRules.StartOfDayUtc(today, zone);
			var until = AuditLogRules.StartOfDayUtc(today.AddDays(1), zone);
			// What was recorded before either privacy setting last changed stays unseen: the person may have been hidden then.
			var changes = await repository.GetQueryable<GpsDeviceLocationPrivacy>(p => p.GpsDeviceId == deviceId).Select(p => p.LatestUpdate).ToListAsync(cancellationToken);
			if (set.UserOfDevice.TryGetValue(deviceId, out var owner))
				changes.AddRange(await repository.GetQueryable<UserLocationPrivacy>(p => p.UserId == owner).Select(p => p.LatestUpdate).ToListAsync(cancellationToken));
			foreach (var change in changes)
				if (change > since) since = change;

			var points = await repository.GetQueryable<MobileGpsDeviceTrackPoint>(p => p.GpsDeviceId == deviceId && p.CompanyId == companyId
					&& p.LocationAccuracy != GPSLocationAccuracy.Bad && p.DeviceDate >= since && p.DeviceDate < until)
				.AsNoTracking().OrderByDescending(p => p.DeviceDate).ThenByDescending(p => p.Id).Take(TrackPoints + 1)
				.Select(p => new { p.Location, p.DeviceDate }).ToListAsync(cancellationToken);
			var track = new FieldAppTrackDto { IsLimited = points.Count > TrackPoints };
			track.Points = points.Take(TrackPoints).Reverse().Select(p => new FieldAppTrackPointDto { Latitude = p.Location.Y, Longitude = p.Location.X, Date = p.DeviceDate }).ToList();
			return (access, track);
		}
	}
}
