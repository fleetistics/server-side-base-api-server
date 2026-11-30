using System.ComponentModel.DataAnnotations;

namespace api_server.Missions
{
    public class MissionPrimaryTargetUserAssignDto
    {
        [Required]
        public int? TargetUserId { get; set; }
    }
}
