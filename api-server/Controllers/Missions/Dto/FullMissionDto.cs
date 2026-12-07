

namespace api_server.Missions
{
	/// <summary>A mission with its details.</summary>
	public class FullMissionDto
	{
		public required MissionDto Mission { get; set; }
		public MissionDetailsDto? MissionDetails { get; set; }
		//public MissionPrimaryTargetUserDto? PrimaryTargetUser { get; set; }
	}
}
