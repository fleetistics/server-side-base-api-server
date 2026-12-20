namespace db_model.Geocoding
{
    /// <summary>Lengths shared by the cache tables and the geocoding request DTOs (ai-rules/controllers-business-logic.md section 6.4).</summary>
    public static class GeocodingLimits
    {
        public const int Language = 10;
        public const int QueryKey = 64;
        public const int Provider = 40;
        /// <summary>Free-text query and every structured part of a search.</summary>
        public const int QueryText = 300;
        public const int Countries = 100;
        public const int NearAndBounds = 100;
    }
}
