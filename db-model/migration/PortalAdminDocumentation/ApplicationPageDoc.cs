namespace db_model.PortalAdminDocumentation
{
    /// <summary>
    /// The authored guidance of one <c>ApplicationPage</c> (Portal Admin &gt; Documentation). A 1:1 detail of the page:
    /// the page id is both key and foreign key, and deleting the page deletes this row.
    /// </summary>
    public class ApplicationPageDoc
    {
        /// <summary>The page this guidance describes. Key and foreign key to <c>application_page</c>.</summary>
        public int ApplicationPageId { get; set; }

        /// <summary>Plain-language overview of the screen. Null when none was written.</summary>
        public string? Overview { get; set; }

        /// <summary>
        /// JSON list of strings: what the screen can do, in display order. An ordered list for display only; it is never filtered or joined on,
        /// which is why it is one jsonb column and not a child table.
        /// </summary>
        public string CapabilitiesJson { get; set; } = "[]";

        /// <summary>JSON list of strings: the numbered "how to" steps, in display order. Display only, never filtered on (see <see cref="CapabilitiesJson"/>).</summary>
        public string StepsJson { get; set; } = "[]";

        /// <summary>A short tip shown under the steps (Support &amp; Training &gt; Documentation, customer guidance). Null when there is none; Portal Admin pages do not use it.</summary>
        public string? Tips { get; set; }

        /// <summary>The day the guidance was last reviewed (a calendar date, not a moment).</summary>
        public DateOnly? ReviewedAt { get; set; }

        /// <summary>The user who saved the guidance last. Null when unknown or when that user was deleted.</summary>
        public int? UpdatedByUserId { get; set; }

        /// <summary>Version stamp (optimistic concurrency token). Set by the database; code never sets it.</summary>
        public DateTime LatestUpdate { get; set; }
    }
}
