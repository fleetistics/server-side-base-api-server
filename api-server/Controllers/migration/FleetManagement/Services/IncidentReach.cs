using api_server.OrgAccess;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>The organization level rule for incidents: the asset decides, without one the driver; who reported it always sees it. Shared by the incident, its files and shares.</summary>
	public static class IncidentReach
	{
		public static IQueryable<FleetIncident> Seen(IOrgAccessService access, OrgReach reach, IQueryable<FleetIncident> incidents) =>
			access.Records(reach, incidents, i => i.CompanyAssetId, i => i.DriverUserId, i => (int?)i.CreatedByUserId);
	}
}
