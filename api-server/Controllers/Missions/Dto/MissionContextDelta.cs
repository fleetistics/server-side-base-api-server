using api_server.BusinessLogic.Dto;
using api_server.Companies;
using api_server.Controllers.MapData.Dto;
using api_server.Controllers.Missions.Dto;
using api_server.Fleet;
using api_server.Medias;
using api_server.Messages;
using api_server.Missions;
using api_server.Teams;
using api_server.Users;

namespace api_server.Missions
{
    public class MissionContextDelta
    {
        public required long DbLastUpdate { get; set; }

        public bool? DoReloadAll { get; set; }

        public List<MissionMemberDto>? MemberUsers { get; set; }

        public MissionPrimaryTargetUserDto? MissionPrimaryTargetUser { get; set; }


        public List<UserDto>? Users { get; set; }

        public List<UserLocationPrivacyDto>? UserLocationPrivacies { get; set; }

        public List<UserEmergencyAlertDto>? UserEmergencyAlerts { get; set; }

        public List<UserMessageWithReadStatusDto>? UserMessages { get; set; }


        public List<GpsDeviceMapStateDto>? GpsDeviceMapStates { get; set; }


    }
}
