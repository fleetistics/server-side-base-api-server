using System.ComponentModel.DataAnnotations;

namespace api_server.Missions
{
    public class JoinMissionRequestData
    {
        [Required]
        [MaxLength(256)]
        public required string JoinKey { get; set; }
    }
}
