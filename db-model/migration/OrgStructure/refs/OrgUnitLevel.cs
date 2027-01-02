namespace db_model.OrgStructure
{
	/// <summary>
	/// The level of an <see cref="OrgUnit"/>. The rank is the Id: a smaller Id is a higher level, and levels are compared by Id.
	/// Levels may be skipped (a Branch can sit directly under a Region, a Division or the Corporate root).
	/// </summary>
	public class OrgUnitLevel
	{
		/// <summary>Only the root of a company's tree has this level, and the root has no other.</summary>
		public const short Corporate = 1;
		public const short Division = 2;
		public const short Region = 3;
		public const short Branch = 4;
		/// <summary>The lowest level, below a Branch: a Department has no children.</summary>
		public const short Department = 5;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
