namespace db_model.MapIcons
{
    /// <summary>The four colour variants every library icon has (<see cref="MapIconFile.ColorId"/>, <see cref="MapIconAssignment.ColorId"/>).</summary>
    public class MapIconColor
    {
        public const short Blue = 1;
        public const short Orange = 2;
        public const short Red = 3;
        public const short Black = 4;

        public short Id { get; set; }
        /// <summary>Short stable key (<c>blue</c>, <c>orange</c>, <c>red</c>, <c>black</c>); also the colour part of the pack's file names.</summary>
        public string Key { get; set; } = default!;
        public string Name { get; set; } = default!;
        /// <summary>The colour as <c>#rrggbb</c>. One source for icons and for cluster rings, so the two never drift.</summary>
        public string Hex { get; set; } = default!;
        public short SortOrder { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
