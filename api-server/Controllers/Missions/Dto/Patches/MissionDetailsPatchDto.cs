using api_server.Medias;
using exs.commons.Json;

namespace api_server.Missions
{
    public enum MissionMediaGroupKey : short
    {
        SuspectPhoto = 1
    }
    public class MissionDetailsPatchDto : InboundMediaAttachableDto
	{
		public Optional<string?> IncidentName { get; set; }
		public Optional<string?> Notes { get; set; }
		public Optional<string?> SubjectName { get; set; }
		public Optional<string?> Age { get; set; }
		public Optional<string?> Sex { get; set; }
		public Optional<string?> Race { get; set; }
		public Optional<string?> Description { get; set; }
		public Optional<string?> LastLocation { get; set; }
		public Optional<DateTime?> LastSeenDate { get; set; }
		public Optional<string?> VehicleDescription { get; set; }
		public Optional<string?> LicensePlate { get; set; }
		public Optional<string?> Weapons { get; set; }
		public Optional<string?> UniqueFeatures { get; set; }
		public Optional<string?> SpecialInstructions { get; set; }
		public Optional<string?> RallyPoint { get; set; }
		public Optional<string?> RaidAddress { get; set; }
		public Optional<string?> TeamLeadName { get; set; }
		public Optional<string?> TeamLeadPhone { get; set; }
		public Optional<string?> TeamLeadEmail { get; set; }
		public Optional<string?> TeamLeadNotes { get; set; }
		public Optional<bool> RequirePhotoId { get; set; }
	}
}
