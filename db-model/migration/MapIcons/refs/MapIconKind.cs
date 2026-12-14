namespace db_model.MapIcons
{
    /// <summary>
    /// Second part of an assignment slot: what exactly within the category (a truck, a tornado). Null in a slot means "any kind".
    /// The id is unique across categories; <see cref="CategoryId"/> says which category a kind belongs to.
    /// </summary>
    public class MapIconKind
    {
        // Assets: the same numbers as GpsAssetType, so a device's AssetTypeId is its kind id.
        public const short Phone = 1;
        public const short Car = 2;
        public const short Pickup = 3;
        public const short Truck = 4;
        public const short Van = 5;
        public const short Bus = 6;
        public const short Motorcycle = 7;
        public const short Trailer = 8;
        public const short Equipment = 9;
        public const short Other = 10;

        // Asset alerts.
        public const short LowBattery = 101;
        public const short EngineFault = 102;

        public short Id { get; set; }
        public short CategoryId { get; set; }
        /// <summary>Stable key the client uses to name the kind (<c>truck</c>, <c>low_battery</c>); a weather alert supplies its own.</summary>
        public string Key { get; set; } = default!;
        public string Name { get; set; } = default!;
        public short SortOrder { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
