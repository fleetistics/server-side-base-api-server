namespace db_model.WeatherAlerts
{
    /// <summary>
    /// An Environment Canada CAP file the feeder has already read (a message is one file). Lets a poll fetch only the file names it has not
    /// seen. The feeder deletes rows older than 3 days (the folders it lists are today's and yesterday's).
    /// </summary>
    public class WeatherAlertSeenFile
    {
        public long Id { get; set; }
        /// <summary>Path below the CAP root: <c>20261216/CWTO/12/file.cap</c>. Unique.</summary>
        public string Name { get; set; } = default!;
        public DateTime SeenDate { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
