namespace db_model.Geocoding
{
    /// <summary>
    /// One kept answer of the geocoder's search (geocoding_spec.md section 6). The key is a hash of the normalised request: the text people typed is
    /// deliberately NOT stored (users search for home addresses). Never an autocomplete answer, never a failure.
    /// </summary>
    public class GeocodeSearchCache
    {
        public long Id { get; set; }

        /// <summary>Lower-case hex SHA-256 of the normalised request (<c>GeocodeCacheKeys.SearchKey</c>). Unique.</summary>
        public string QueryKey { get; set; } = default!;
        /// <summary>ISO 639-1, lower case. Part of the hash already; kept as a column for the retention overview.</summary>
        public string Language { get; set; } = default!;

        /// <summary>The places as the geocoder returns them, with <c>"v":1</c>; null means NotFound. Never filtered on.</summary>
        public string? Result { get; set; }
        /// <summary>The configuration key of the provider that answered.</summary>
        public string Provider { get; set; } = default!;

        /// <summary>UTC, set on the first insert and refreshed by an upsert.</summary>
        public DateTime CreationDate { get; set; }
        /// <summary>UTC. After this moment the answer is a miss and the cleanup may delete it.</summary>
        public DateTime ExpirationDate { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
