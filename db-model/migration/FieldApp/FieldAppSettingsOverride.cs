namespace db_model.FieldApp
{
	/// <summary>A tile shown or hidden for one person, as part of one settings version.</summary>
	public class FieldAppSettingsOverride
	{
		public int VersionId { get; set; }
		public int UserId { get; set; }
		public string ModuleId { get; set; } = default!;
		public bool IsShown { get; set; }
	}
}
