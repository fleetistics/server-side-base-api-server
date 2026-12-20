namespace db_model.PortalAdminDocumentation
{
    /// <summary>Length and count limits of the Portal Admin guidance. Shared by the database configuration and the request DTO.</summary>
    public static class PortalAdminDocumentationLimits
    {
        /// <summary>Longest overview text.</summary>
        public const int OverviewMax = 2000;

        /// <summary>Longest single capability or step.</summary>
        public const int ItemMax = 300;

        /// <summary>Most capabilities per page.</summary>
        public const int CapabilitiesMax = 30;

        /// <summary>Most steps per page.</summary>
        public const int StepsMax = 20;

        /// <summary>Longest <c>Version</c> text (a tick count is at most 19 digits).</summary>
        public const int VersionMax = 32;
    }
}
