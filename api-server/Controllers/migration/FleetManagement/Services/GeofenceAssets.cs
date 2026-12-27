using api_server.CompanyMap;
using exs.Database.Commons.Interfaces;

namespace api_server.FleetManagement
{
	internal static class GeofenceAssets
	{
		/// <summary>The devices whose positions may be used, by the company map's rules: active and not private. The Visible map status is checked where the position is read.</summary>
		public static async Task<int[]> ShownDeviceIdsAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var members = await CompanyMapDeviceSetReader.ReadMemberIdsAsync(repository, companyId, cancellationToken);
			var set = await CompanyMapDeviceSetReader.ReadAsync(repository, companyId, members, cancellationToken);
			return set.ActiveDeviceIds.Where(id => !set.HiddenDeviceIds.Contains(id)).ToArray();
		}
	}
}
