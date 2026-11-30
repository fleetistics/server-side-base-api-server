

namespace api_server.Missions
{
	/// <summary>A mission with its details.</summary>
	public class FullMissionDto
	{
		public MissionDto Mission { get; set; } = default!;
		public MissionDetailsDto? MissionDetails { get; set; }
		//public MissionPrimaryTargetUserDto? PrimaryTargetUser { get; set; }
	}
}
