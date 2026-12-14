namespace db_model.MapIcons
{
    /// <summary>
    /// One icon of the map icon library (see companyMapIcons_spec.md). The picture itself is four files, one per colour
    /// (<see cref="MapIconFile"/>). Library rows are shared by every company and are never deleted: an icon that is no longer
    /// wanted becomes <see cref="MapIconStatus.Hidden"/>, because assignments may still use it.
    /// </summary>
    public class MapIcon
    {
        public int Id { get; set; }

        /// <summary>
        /// Stable string id, unique: the supplied pack's <c>up-...</c> (uploaded), <c>wx-...</c> (weather) and <c>cc-...</c> (designed)
        /// ids, and <c>up-&lt;slug&gt;</c> for an icon made in the portal. The importer matches on it, so importing the same pack
        /// twice changes nothing. Not shown to users.
        /// </summary>
        public string Code { get; set; } = default!;
        /// <summary>Display name. Not unique: the pack has two "Lightening" icons in Weather, and "Hazmat" and "Road Closure" in two categories.</summary>
        public string Name { get; set; } = default!;
        /// <summary>The library group the icon is shown under (<see cref="MapIconCategory"/>). Any icon can still be assigned to any slot.</summary>
        public short CategoryId { get; set; }
        /// <summary>Space-separated search tags; empty when there are none.</summary>
        public string Tags { get; set; } = "";
        /// <summary><see cref="MapIconStatus"/>.</summary>
        public short StatusId { get; set; }

        /// <summary>UTC, set once on insert.</summary>
        public DateTime CreationDate { get; set; }
        /// <summary>UTC. When the icon was last edited or one of its files replaced after it was created; null for an icon nobody has touched. The "Edited or replaced" counter counts these.</summary>
        public DateTime? EditedDate { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
