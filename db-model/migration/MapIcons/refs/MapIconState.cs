namespace db_model.MapIcons
{
    /// <summary>
    /// Third part of an assignment slot: the state of the thing (moving, idle ...). Null in a slot means "any state".
    /// Asset alerts have no state in version 1.
    /// </summary>
    public class MapIconState
    {
        // Assets. The client derives them from the device's activity status; Offline from the age of its last update.
        public const short Moving = 1;
        public const short Idle = 2;
        public const short Parked = 3;
        public const short Offline = 4;

        public short Id { get; set; }
        public short CategoryId { get; set; }
        public string Key { get; set; } = default!;
        public string Name { get; set; } = default!;
        public short SortOrder { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
