using NetTopologySuite.Geometries;

namespace db_model.WeatherAlerts
{
    /// <summary>
    /// One alert as the user sees it: a chain of provider messages (an Alert and its Updates) with the current state. The feeder is the
    /// only writer. Kept for history after it ended (<c>WeatherAlerts:Retention:AlertsDays</c>, 400 days by default). An alert is active
    /// while <see cref="EndedDate"/> is null.
    /// </summary>
    public class WeatherAlert
    {
        public int Id { get; set; }
        /// <summary><see cref="WeatherAlertProvider"/> value.</summary>
        public short ProviderId { get; set; }
        /// <summary>Provider id of the message that started the chain.</summary>
        public string FirstProviderMessageId { get; set; } = default!;
        /// <summary>Provider id of the newest message that changed the chain.</summary>
        public string CurrentProviderMessageId { get; set; } = default!;

        public int EventTypeId { get; set; }
        /// <summary>The kind of <see cref="EventTypeId"/> at the time of the last message; kept here so "all tornado alerts" needs no join.</summary>
        public short EventKindId { get; set; }
        public short LevelId { get; set; }
        public short SeverityId { get; set; }
        public short UrgencyId { get; set; }
        public short CertaintyId { get; set; }
        public short CategoryId { get; set; }
        public short? ResponseId { get; set; }
        /// <summary><see cref="WeatherAlertStatus"/> value; always Actual today (other statuses never create a chain).</summary>
        public short StatusId { get; set; } = WeatherAlertStatus.Actual;

        /// <summary>
        /// True when every zone of the alert is a marine zone (NWS) or the alert is a marine product. The map switches land and marine
        /// alerts on and off separately, and vehicles are matched only against land alerts.
        /// </summary>
        public bool IsMarine { get; set; }
        /// <summary>The provider's own colour word (ECCC: yellow, orange, red), informational.</summary>
        public string? ProviderColour { get; set; }

        public string? Headline { get; set; }
        public string? Description { get; set; }
        public string? Instructions { get; set; }
        /// <summary>French texts (ECCC sends both languages); null for other providers.</summary>
        public string? HeadlineFr { get; set; }
        public string? DescriptionFr { get; set; }
        public string? InstructionsFr { get; set; }
        public string? AreaDescription { get; set; }

        /// <summary>When the first message of the chain was sent.</summary>
        public DateTime FirstSentDate { get; set; }
        /// <summary>When the newest message of the chain was sent.</summary>
        public DateTime LastSentDate { get; set; }
        public DateTime? EffectiveDate { get; set; }
        public DateTime? OnsetDate { get; set; }
        public DateTime? EndDate { get; set; }
        /// <summary>The message's own expiry. NWS often reissues before it, so the end of the chain is decided by <see cref="EndDate"/>, then this, then the feed (see <see cref="WeatherAlertEndReason"/>).</summary>
        public DateTime? ExpirationDate { get; set; }
        public DateTime? EndedDate { get; set; }
        /// <summary><see cref="WeatherAlertEndReason"/> value; set together with <see cref="EndedDate"/>.</summary>
        public short? EndReasonId { get; set; }

        /// <summary><see cref="WeatherAlertAreaSource"/> value; null while there is no area. Decides whether a zone refresh may rebuild the area.</summary>
        public short? AreaSourceId { get; set; }
        /// <summary>The resolved area (WGS84, longitude/latitude). Null for an alert without usable geometry: it is stored but never matches a vehicle.</summary>
        public MultiPolygon? Area { get; set; }
        /// <summary><c>ST_SimplifyPreserveTopology(Area, 0.01)</c>, for drawing: about 25 times smaller than the area.</summary>
        public MultiPolygon? AreaSimplified { get; set; }
        /// <summary><c>ST_PointOnSurface(Area)</c>: always inside the area, unlike the centroid of a coastal or multi-part area.</summary>
        public Point? IconPoint { get; set; }
        public double? BboxMinLongitude { get; set; }
        public double? BboxMinLatitude { get; set; }
        public double? BboxMaxLongitude { get; set; }
        public double? BboxMaxLatitude { get; set; }
        /// <summary>NWS UGC zone codes (or SAME codes of IPAWS) the area was built from; empty when the area came as polygons.</summary>
        public string[] ZoneCodes { get; set; } = [];
        /// <summary>Bumped every time <see cref="Area"/> changes; matching re-runs for a chain whose version moved.</summary>
        public int AreaVersion { get; set; }
        /// <summary>
        /// The distance (metres) the nearby zone (<see cref="WeatherAlertNearbyPart"/>) was built with, from the alert's <see cref="WeatherAlertNearbyRule"/>;
        /// null = no nearby zone. Compared with the rule to find zones that must be rebuilt.
        /// </summary>
        public int? NearbyDistanceM { get; set; }

        public DateTime CreationDate { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
