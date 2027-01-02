using api_server.Controllers.Menu.Services;
using db_model.Companies;
using db_model.Companies.refs;

namespace api_server.RoleGuards
{
	/// <summary>
	/// The menu items the default roles do not offer: those only a site owner may have (what a dealer is refused, because dealers use the default roles
	/// too), and a group without a page whose children are all such items. Their stored rows stay as they are.
	/// </summary>
	public static class PortalAdminBranch
	{
		public static HashSet<int> ItemIds(MenuScope? scope)
		{
			if (scope == null) return [];
			var hidden = CompanyLevelRules.ExcludedItemIds(scope.Items, scope.Pages, CompanyPermissionLevel.Dealer);
			var children = scope.Items.Where(i => i.ParentId != null).ToLookup(i => i.ParentId!.Value);
			bool added;
			do
			{
				added = false;
				foreach (var group in scope.Items.Where(i => i.ApplicationPageId == null && !hidden.Contains(i.Id)))
				{
					if (children[group.Id].Any() && children[group.Id].All(c => hidden.Contains(c.Id))) added |= hidden.Add(group.Id);
				}
			}
			while (added);
			return hidden;
		}
	}
}
