namespace db_model.AppStructure
{
	public class ApplicationPage
	{
		public int Id { get; set; }
		public required string Path { get; set; }
		public short ClientApplicationId { get; set; }
		public required string CodeClassName { get; set; } 
		public short CodeSyncState { get; set; }

        public int? AliasPageId { get; set; }
        public string? AliasJsonParameters { get; set; }
        public short StatusId { get; set; }
        public short DevKind { get; set; }

        public string? Title { get; set; }
		public string? Description { get; set; }
		public string? KbItemKey { get; set; }
		public bool? IsNotForMenu { get; set; }
		public short? CompanyPermissionLevelId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
    public static class EApplicationPageStatus
    {
        public const short Active = 1;
        public const short Developing = 2;
        public const short Disabled = 3;
        public const short Removed = 4;
    }
    public static class EApplicationPageDevKind
    {
        public const short Development = 1;
        public const short Migration = 2;
        public const short Stub = 3;
    }
}
