using System.Diagnostics.CodeAnalysis;
using db_model.Team;

namespace api_server.Controllers.Teams.Dto
{
    public class TeamPrimaryTargetUserDto
    {
        public TeamPrimaryTargetUserDto() { }

        [SetsRequiredMembers]
        public TeamPrimaryTargetUserDto(TeamPrimaryTargetUser model)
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
