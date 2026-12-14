namespace db_model.MapIcons
{
    /// <summary>
    /// One colour variant of a <see cref="MapIcon"/>: the SVG file and its preview. The files themselves live in the icon folder
    /// of the server (<c>MapIcons:Folder</c>), named by a hash of their content, so a replaced file always has a new name and an
    /// old name can be cached forever. This row only points at them.
    /// </summary>
    public class MapIconFile
    {
        public int Id { get; set; }

        public int IconId { get; set; }
        /// <summary><see cref="MapIconColor"/>. An icon has at most one file per colour.</summary>
        public short ColorId { get; set; }

        /// <summary>
        /// Name of the SVG in the icon folder: the SHA-256 of the cleaned file as 64 hex characters plus <c>.svg</c>. Two icons or
        /// colours with identical bytes share one stored file, so this is not unique.
        /// </summary>
        public string FileKey { get; set; } = default!;
        /// <summary>Name of the file the portal owner uploaded, shown as "From your upload". Null for a designed icon.</summary>
        public string? OriginalFileName { get; set; }
        /// <summary>Name of the 130 x 130 PNG preview in the icon folder (hash plus <c>.png</c>). Null when there is none yet, for example after the file was replaced.</summary>
        public string? PreviewKey { get; set; }
        /// <summary>Starts at 1 and goes up by one each time the file is replaced.</summary>
        public int Version { get; set; }

        /// <summary>UTC. When this file was imported or last replaced.</summary>
        public DateTime UploadDate { get; set; }
        /// <summary>Who uploaded it; null for an import.</summary>
        public int? UploadedByUserId { get; set; }

        public DateTime LatestUpdate { get; set; }
        /// <summary>
        /// The <see cref="FileKey"/> this colour had when the library brought it in (a pack import, or the creation of the icon). "Reset to library" puts it
        /// back. It follows a pack import, since the pack is the library's source of truth. Null when it is not known (a file replaced before this was recorded),
        /// and such a colour cannot be reset. A colour counts as replaced when this is set and differs from <see cref="FileKey"/>.
        /// </summary>
        public string? LibraryFileKey { get; set; }
        /// <summary>The <see cref="PreviewKey"/> that went with <see cref="LibraryFileKey"/>; null when it had none.</summary>
        public string? LibraryPreviewKey { get; set; }
        /// <summary>The <see cref="OriginalFileName"/> that went with <see cref="LibraryFileKey"/>; null when it had none.</summary>
        public string? LibraryOriginalFileName { get; set; }
    }
}
