namespace db_model.Security
{
	/// <summary>
	/// A password a person used before, kept so that the company rule "no reuse of recent passwords" can be checked. It belongs to the person, not to a
	/// company. The hash never reaches a DTO, a log or an audit row.
	/// </summary>
	public class UserPasswordHistory
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		public required string PasswordHash { get; set; }
		/// <summary>When this password was replaced (UTC).</summary>
		public DateTime ReplacedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
