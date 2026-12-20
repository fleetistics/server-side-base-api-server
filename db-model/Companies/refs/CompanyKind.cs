namespace db_model.Companies
{ 

    public class CompanyKind
    {
        public const short Account = 1;
        public const short ContactsEntry = 2;
        public const short SingleMissionHolder = 3;
        public const short PublicUserCompany = 4;
        public const short System = 0;

        public short Id { get; set; }
        public required string Name { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
