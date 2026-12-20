namespace db_model.Geocoding
{
    /// <summary>
    /// One kept answer of the geocoder's reverse lookup (geocoding_spec.md section 6): the address of a point, so a parked fleet does not ask a provider again.
    /// Only answers of providers whose terms allow storing them (<c>MayStore</c>) land here, never an autocomplete answer and never a failure.
    /// The table holds no company data and no user: the key is a grid cell and a language. Rows are never updated by hand; the geocoder upserts them and
    /// <c>GeocodeCacheCleanup</c> deletes the expired ones (growth: at most one row per 11 m cell and language that was asked and may be stored; retention: <see cref="ExpirationDate"/>).
    /// </summary>
    public class GeocodeReverseCache
    {
        /// <summary>Long: a cache of points can pass 2^31 rows over the years.</summary>
        public long Id { get; set; }

        /// <summary>Latitude of the grid cell in whole units of 10^-decimals degrees (4 decimals: degrees × 10000).</summary>
        public int CellLat { get; set; }
        /// <summary>Longitude of the grid cell, in the same units as <see cref="CellLat"/>.</summary>
        public int CellLon { get; set; }
        /// <summary>ISO 639-1, lower case.</summary>
        public string Language { get; set; } = default!;

        /// <summary>
        /// The places as the geocoder returns them, written by <c>GeocodeCacheJson</c> with a <c>"v":1</c> field; null means NotFound (nothing is at that point).
        /// Never filtered or joined on, which is why it is jsonb and not columns. An entry of another version is read as a miss.
        /// </summary>
        public string? Result { get; set; }
        /// <summary>The configuration key of the provider that answered (for example "nominatim-us").</summary>
        public string Provider { get; set; } = default!;

        /// <summary>UTC, set on the first insert and refreshed by an upsert.</summary>
        public DateTime CreationDate { get; set; }
        /// <summary>UTC. After this moment the answer is a miss and the cleanup may delete it.</summary>
        public DateTime ExpirationDate { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
