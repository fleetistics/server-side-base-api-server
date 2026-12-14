namespace db_model.MapIcons
{
    /// <summary>
    /// First part of an icon assignment slot (<see cref="MapIconAssignment"/>): what kind of thing the map draws. It is also the
    /// library's grouping of icons (<see cref="MapIcon.CategoryId"/>), as the Map Icons screen shows it. A category the map draws
    /// holds how big and where anchored its icons are, so a library icon needs no per-slot size; a category the map does not draw
    /// (<see cref="Road"/>, <see cref="Controls"/>) has no size and no anchor and takes no assignments.
    /// </summary>
    public class MapIconCategory
    {
        /// <summary>The marker of an asset (a vehicle, a tracker, a phone). Kinds are <see cref="MapIconKind"/> rows with the same numbers as GpsAssetType.</summary>
        public const short Assets = 1;
        /// <summary>The badge drawn above an asset's name pill when it has an alert (low battery, engine fault). Separate from the asset's own state.</summary>
        public const short AssetAlert = 2;
        /// <summary>Weather alerts on the map. The kinds and states come with the alert itself and are added later.</summary>
        public const short Weather = 3;
        /// <summary>Library only: road, hours-of-service and other icons. Not drawn on the map yet, so there are no kinds, states or assignments.</summary>
        public const short Road = 4;
        /// <summary>Library only: map controls and app icons. Not drawn on the map.</summary>
        public const short Controls = 5;

        public short Id { get; set; }
        public string Key { get; set; } = default!;
        public string Name { get; set; } = default!;
        /// <summary>Order of the category in lists and on tabs.</summary>
        public short SortOrder { get; set; }
        /// <summary>Drawn size in css pixels (the icon is square). Null = the map does not draw this category: it is only a group of the library.</summary>
        public short? IconSize { get; set; }
        /// <summary>Anchor as a fraction of the icon's width: 0.5 puts the icon's centre on the map position. Null when <see cref="IconSize"/> is.</summary>
        public double? AnchorX { get; set; }
        /// <summary>Anchor as a fraction of the icon's height. Null when <see cref="IconSize"/> is.</summary>
        public double? AnchorY { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
