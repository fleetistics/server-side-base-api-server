namespace db_model.CustomerDocumentation
{
    /// <summary>Length and count limits of the customer guidance (Support &amp; Training &gt; Documentation). Shared by the database configuration and the request validation.</summary>
    public static class CustomerDocumentationLimits
    {
        /// <summary>Longest overview text.</summary>
        public const int OverviewMax = 2000;

        /// <summary>Most steps per page.</summary>
        public const int StepsMax = 20;

        /// <summary>Longest single step.</summary>
        public const int ItemMax = 300;

        /// <summary>Longest tip text.</summary>
        public const int TipsMax = 1000;
    }
}
