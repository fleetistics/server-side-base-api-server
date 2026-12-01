namespace api_server.Missions
{
	public sealed class SetFavoriteUserRequestData
	{
		/// <summary>The user to add to / remove from the current user's favorites.</summary>
		public int UserId { get; set; }

		/// <summary>true adds the user to favorites, false removes them.</summary>
		public bool IsFavorite { get; set; }
	}
}
