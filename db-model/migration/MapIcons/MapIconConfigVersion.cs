namespace db_model.MapIcons
{
    /// <summary>
    /// Counter that changes whenever what a company's map would draw changes, so a client refetches the icon config only when it
    /// differs (see companyMapIcons_spec.md, section 4.4). One row for the platform (null <see cref="CompanyId"/>: a library change or
    /// a platform default changed, which concerns every company) and one per company that has changed its own assignments.
    /// A client's version is the pair "platform.company"; a company with no row counts as 0. Written in the same transaction as the
    /// change it announces; a missing row is created by the first change.
    /// </summary>
    public class MapIconConfigVersion
    {
        public int Id { get; set; }

        /// <summary>Null = the platform row. Unique, so there is at most one row for each company and one for the platform.</summary>
        public int? CompanyId { get; set; }
        /// <summary>Goes up by one with every change.</summary>
        public long Version { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
