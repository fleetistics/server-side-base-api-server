namespace db_model.Companies
{
    public class Company
    {
        public int Id { get; set; }
        public required string Name { get; set; }

        public short KindId { get; set; }
        public short StatusId { get; set; }
        public short? PermissionLevelId { get; set; }
		public DateTime LatestUpdate { get; set; }
    }
}
