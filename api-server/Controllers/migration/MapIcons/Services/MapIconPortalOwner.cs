using api_server.Controllers.Menu.Services;

namespace api_server.MapIcons
{
	/// <summary>Who may change the platform-wide icon library and the platform defaults.</summary>
	public interface IMapIconPortalOwner
	{
		/// <summary>True when <paramref name="userId"/> is a portal owner.</summary>
		bool IsPortalOwner(int userId);
	}

	/// <summary>
	/// The portal owners are the users of <c>Menu:SuperUserIds</c> (an array of user ids), the same list that sees the whole menu of whatever
	/// company they work in. Read once at start, like the menu does.
	/// </summary>
	public sealed class MapIconPortalOwner : IMapIconPortalOwner
	{
		private readonly int[] mOwnerIds;

		public MapIconPortalOwner(IConfiguration configuration)
		{
			mOwnerIds = configuration.GetSection(MenuService.SuperUserIdsKey).Get<int[]>() ?? [];
		}

		public bool IsPortalOwner(int userId) => mOwnerIds.Contains(userId);
	}
}
