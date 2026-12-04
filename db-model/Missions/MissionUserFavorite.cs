using System;

namespace db_model.Missions
{
	/// <summary>A user the owner (UserId) marked as favorite within a company. One row per (UserId, CompanyId, FavoriteUserId).</summary>
	public class MissionUserFavorite
	{
		public int Id { get; set; }

		public int UserId { get; set; }
		public int CompanyId { get; set; }
		public int FavoriteUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
