namespace api_server.Controllers.Missions.Dto
{
    public class MissionMemberDto
    {
        public required int UserId { get; set; }
        public int? GpsDeviceId { get; set; }
        public required long MemberChangedSince { get; set; }
        public required bool IsMember { get; set; }

    }
}
