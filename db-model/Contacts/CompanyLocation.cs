namespace db_model.Contacts
{
    /// <summary>An address of a company: a job site, the billing address, or one place that is both ("same as job address").</summary>
    public class CompanyLocation
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }

        public string? Name { get; set; }
        public string? Street { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Zip { get; set; }

        /// <summary>WGS84 latitude of the address, -90..90. Null until somebody fills it (by hand today, from geocoding later); both or neither of <see cref="Latitude"/> and <see cref="Longitude"/> are set. Read by the map weather forecast for "All assets".</summary>
        public double? Latitude { get; set; }
        /// <summary>WGS84 longitude of the address, -180..180. See <see cref="Latitude"/>.</summary>
        public double? Longitude { get; set; }

        public bool IsJobSite { get; set; }
        public bool IsBilling { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
