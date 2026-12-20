namespace db_model.AuditLogs
{
	/// <summary>What an <see cref="AuditLog"/> row did ("User login", "Report exported"). Seeded by <see cref="AuditActionTypeSeed"/>.</summary>
	public class AuditActionType
	{
		public short Id { get; set; }
		public short CategoryId { get; set; }
		public required string Name { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
