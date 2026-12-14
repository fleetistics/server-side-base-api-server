namespace db_model.MapIcons
{
    /// <summary>
    /// Says which icon, in which colour, the map draws for a slot: a category, a kind and a state, where a null kind or state
    /// means "any". With a null <see cref="CompanyId"/> it is a platform default that every company inherits; with a company it is
    /// that company's own choice. A company's rows always beat the platform's (see companyMapIcons_spec.md section 5).
    /// A company "resets to default" by deleting its row, which is fine for a setting row like this one.
    /// </summary>
    public class MapIconAssignment
    {
        public int Id { get; set; }

        /// <summary>Null = a platform default. Otherwise the company whose map this applies to.</summary>
        public int? CompanyId { get; set; }

        /// <summary><see cref="MapIconCategory"/>.</summary>
        public short CategoryId { get; set; }
        /// <summary><see cref="MapIconKind"/> of that category, or null for any kind.</summary>
        public short? KindId { get; set; }
        /// <summary><see cref="MapIconState"/> of that category, or null for any state.</summary>
        public short? StateId { get; set; }

        public int IconId { get; set; }
        /// <summary><see cref="MapIconColor"/>. The customer chooses the colour with the icon.</summary>
        public short ColorId { get; set; }

        /// <summary>
        /// Optional per-slot overrides as JSON, <c>{ "size": 36, "anchor": [0.5, 1] }</c>. Never filtered on, so jsonb is fine.
        /// Validated when written; a bad value falls back to the category's size and anchor.
        /// </summary>
        public string? ParamsJson { get; set; }

        /// <summary>Who last set it.</summary>
        public int? UpdatedByUserId { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
