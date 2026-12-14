namespace db_model.MapIcons
{
    /// <summary>What a <see cref="MapIconChangeLog"/> row records.</summary>
    public class MapIconChangeAction
    {
        public const short ImportPack = 1;
        public const short IconCreated = 2;
        public const short Renamed = 3;
        public const short Retagged = 4;
        public const short MovedCategory = 5;
        public const short Hidden = 6;
        public const short Unhidden = 7;
        public const short FileReplaced = 8;
        public const short AssignmentSet = 9;
        public const short AssignmentReset = 10;
        /// <summary>The owner put the files of an icon back to the library's (one row per colour that changed).</summary>
        public const short FilesReset = 11;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
