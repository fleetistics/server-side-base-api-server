namespace db_model.Companies
{ 

    public class CompanyStatus
    {
        public const short Active = 1;
        public const short Suspended = 13;
		public const short Archived = 14;

		public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
