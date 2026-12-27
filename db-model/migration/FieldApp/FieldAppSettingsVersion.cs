namespace db_model.FieldApp
{
	/// <summary>The field app settings of a company as they were saved. A version is never changed or removed after it was written.</summary>
	public class FieldAppSettingsVersion
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Per company, from 1.</summary>
		public int Number { get; set; }
		/// <summary>JSON: the tiles on or off, the required tiles, the More items on or off and the limits.</summary>
		public string Settings { get; set; } = default!;
		public int UserId { get; set; }
		public DateTime Date { get; set; }
	}
}
