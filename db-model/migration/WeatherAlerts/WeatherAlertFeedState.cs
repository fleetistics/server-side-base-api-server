namespace db_model.WeatherAlerts
{
    /// <summary>One row per feeder job (nws, nws-zones, eccc, openweather, ipaws, ...): when it last ran and how it is doing, for operators and for the jobs' own checkpoints.</summary>
    public class WeatherAlertFeedState
    {
        public int Id { get; set; }
        /// <summary>The job's name, unique.</summary>
        public string Job { get; set; } = default!;
        public DateTime? LastAttemptDate { get; set; }
        /// <summary>When the job last finished without error. The IPAWS job asks the provider for what is newer than this.</summary>
        public DateTime? LastSuccessDate { get; set; }
        public int ConsecutiveFailures { get; set; }
        public string? LastError { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
