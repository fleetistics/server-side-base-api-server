namespace api_server.Missions
{
    public class MissionContextDeltaRequest
    {
        public long? DbLastUpdate { get; set; }
        public long? ServerLastUpdate { get; set; }
        public List<int>? MissedUserIds { get; set; }

    }
}
