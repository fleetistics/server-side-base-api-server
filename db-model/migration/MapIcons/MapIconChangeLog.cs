namespace db_model.MapIcons
{
    /// <summary>
    /// Append-only record of changes to the library and the assignments, for the "Change log" tab. Never edited or deleted.
    /// Growth: a few rows per edit, plus one row per import run, so a handful per week; kept forever, so there is no retention
    /// service. If that ever changes, the (CreationDate) index supports a time-range delete.
    /// </summary>
    public class MapIconChangeLog
    {
        public long Id { get; set; }

        /// <summary>UTC. When the change was made.</summary>
        public DateTime CreationDate { get; set; }
        /// <summary>Who made it; null for a system action such as an import without a user.</summary>
        public int? UserId { get; set; }
        /// <summary>The company whose assignment changed; null for a platform change (the library or a platform default).</summary>
        public int? CompanyId { get; set; }

        /// <summary><see cref="MapIconChangeAction"/>.</summary>
        public short ActionId { get; set; }
        public int? IconId { get; set; }
        public short? ColorId { get; set; }
        /// <summary>
        /// The assignment concerned. Deliberately not a foreign key: a company's reset deletes the assignment row, and the log
        /// must keep saying what it was.
        /// </summary>
        public int? AssignmentId { get; set; }
        /// <summary>What changed (old and new name, the slot, the file name, a list of removals made by the SVG cleaner ...) as JSON. Only read back to show, never filtered on.</summary>
        public string? Details { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
