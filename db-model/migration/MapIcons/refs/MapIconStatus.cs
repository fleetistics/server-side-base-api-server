namespace db_model.MapIcons
{
    /// <summary>State of a library icon (<see cref="MapIcon.StatusId"/>).</summary>
    public class MapIconStatus
    {
        public const short Active = 1;
        /// <summary>
        /// Gone from the picker, so no new assignment can use it. Assignments that already use it keep drawing it (the map
        /// must not lose an icon because the library was tidied). Not terminal: the portal owner can show it again.
        /// </summary>
        public const short Hidden = 2;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
