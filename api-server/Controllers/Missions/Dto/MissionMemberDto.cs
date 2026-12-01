namespace api_server.Controllers.Missions.Dto
{
    public class MissionMemberDto
    {
        public int UserId { get; set; }
        public int? GpsDeviceId { get; set; }
        public long MemberChangedSince { get; set; }
        public bool IsMember { get; set; }

    }
}
