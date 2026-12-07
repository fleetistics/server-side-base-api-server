using System.Diagnostics.CodeAnalysis;
using db_model.Missions;

namespace api_server.Missions
{
    public class MissionPrimaryTargetUserDto
    {
        public MissionPrimaryTargetUserDto() { }

        [SetsRequiredMembers]
        public MissionPrimaryTargetUserDto(MissionPrimaryTargetUser model)
        {
            TargetUserId = model.TargetUserId;
            UpdatedByUserId = model.UpdatedByUserId;
            StatusId = model.StatusId;
            LatestUpdate = model.LatestUpdate;
        }

        public int? TargetUserId { get; set; }
        public int? UpdatedByUserId { get; set; }
        public required short StatusId { get; set; }
        public required DateTime LatestUpdate { get; set; }
    }
}
