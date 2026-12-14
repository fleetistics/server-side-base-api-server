namespace db_model.MapIcons
{
    /// <summary>Text lengths of the map icon library, shared by the database configuration and the request DTOs so they cannot drift apart.</summary>
    public static class MapIconLimits
    {
        public const int CodeMaxLength = 100;
        public const int NameMaxLength = 200;
        public const int TagsMaxLength = 500;
        public const int OriginalFileNameMaxLength = 260;
    }
}
