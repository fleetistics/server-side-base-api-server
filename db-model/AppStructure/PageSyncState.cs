namespace db_model.AppStructure
{
	/// <summary><see cref="ApplicationPage.CodeSyncState"/>: whether the page's file is still in the client application.</summary>
	public static class PageSyncState
	{
		/// <summary>The file exists in the last synchronisation.</summary>
		public const short Present = 1;

		/// <summary>The file was there once and is gone; the row stays because menu items may point at it.</summary>
		public const short Missing = 2;
	}
}
