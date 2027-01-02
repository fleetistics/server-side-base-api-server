using api_server.OrgAccess;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>The organization level rule for work orders: the asset decides; the assignee and the creator always see their own.</summary>
	public static class WorkOrderReach
	{
		public static IQueryable<FleetWorkOrder> Seen(IOrgAccessService access, OrgReach reach, IQueryable<FleetWorkOrder> orders) =>
			access.Records(reach, orders, o => (int?)o.CompanyAssetId, o => o.AssigneeUserId, o => (int?)o.CreatedByUserId);
	}
}
