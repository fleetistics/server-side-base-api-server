namespace db_model.AuditLogs
{
	/// <summary>The group an <see cref="AuditActionType"/> belongs to; the Audit Log page filters and colours by it.</summary>
	public class AuditActionTypeCategory
	{
		public const short Authentication = 1;
		public const short Settings = 2;
		public const short UserManagement = 3;
		public const short DataExport = 4;
		public const short Records = 5;
		public const short System = 6;

		public short Id { get; set; }
		public required string Name { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
