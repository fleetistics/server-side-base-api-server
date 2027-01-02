using db_model.Map;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyMap
{
	public interface ICompanyMapFuelService
	{
		Task<(CompanyMapAccess Access, List<MapFuelDto> Items)> ListAsync(int userId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>Fuel levels for the map's fuel filter. Which devices there are and which are hidden come from the map's own code; hidden ones are not read.</summary>
	public sealed class CompanyMapFuelService(IRepository repository) : ICompanyMapFuelService
	{
		public async Task<(CompanyMapAccess Access, List<MapFuelDto> Items)> ListAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var access = await CompanyMapDeviceSetReader.CheckAccessAsync(repository, userId, companyId, cancellationToken);
			if (access != CompanyMapAccess.Allowed) return (access, []);
			var members = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(repository, companyId, cancellationToken);
			var set = await CompanyMapDeviceSetReader.ReadAsync(repository, companyId, members, cancellationToken);
			var shown = set.ActiveDeviceIds.Where(id => !set.HiddenDeviceIds.Contains(id)).ToList();
			var states = await repository.GetQueryable<GpsDeviceStateData>(s => shown.Contains(s.GpsDeviceId)).AsNoTracking().ToListAsync(cancellationToken);

			var items = new List<MapFuelDto>();
			foreach (var state in states)
			{
				if (DeviceStateData.Parse(state.Data).FuelLevel is { } fuel)
					items.Add(new MapFuelDto { GpsDeviceId = state.GpsDeviceId, Percent = fuel.Value, At = fuel.At });
			}
			return (access, items.OrderBy(i => i.GpsDeviceId).ToList());
		}
	}
}
