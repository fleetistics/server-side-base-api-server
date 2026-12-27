namespace db_model.MediaViewer
{
	/// <summary>
	/// What the Media Viewer keeps about one file: the marks. The file stays where it is, and the company is reached through its order or incident.
	/// Exactly one of the two file references is set. No row means nothing is set.
	/// </summary>
	public class MediaViewerItem
	{
		public int Id { get; set; }
		public int? WorkOrderPhotoId { get; set; }
		public int? IncidentFileId { get; set; }
		public bool IsFlagged { get; set; }
		/// <summary>A locked item cannot be archived.</summary>
		public bool IsLocked { get; set; }
		public bool IsArchived { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
