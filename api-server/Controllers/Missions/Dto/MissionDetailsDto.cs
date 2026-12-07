using System.Diagnostics.CodeAnalysis;
using db_model.Missions;

namespace api_server.Missions
{
    public class MissionDetailsDto
    {
        public MissionDetailsDto() { }

        [SetsRequiredMembers]
        public MissionDetailsDto(MissionDetails details)
        {
            Notes = details.Notes;
            IncidentName = details.IncidentName;
            SubjectName = details.SubjectName;
            Age = details.Age;
            Sex = details.Sex;
            Race = details.Race;
            Description = details.Description;
            LastLocation = details.LastLocation;
            LastSeenDate = details.LastSeenDate;

            VehicleDescription = details.VehicleDescription;
            LicensePlate = details.LicensePlate;
            Weapons = details.Weapons;
            UniqueFeatures = details.UniqueFeatures;
            SpecialInstructions = details.SpecialInstructions;
            RallyPoint = details.RallyPoint;
            RaidAddress = details.RaidAddress;
            TeamLeadName = details.TeamLeadName;
            TeamLeadPhone = details.TeamLeadPhone;
            TeamLeadEmail = details.TeamLeadEmail;
            TeamLeadNotes = details.TeamLeadNotes;
            RequirePhotoId = details.RequirePhotoId;
            Medias = details.Medias?.Select(m => new MissionMediaDto(m)).ToList();
        }
        public string? Notes { get; set; }
        public string? IncidentName { get; set; }
        public string? SubjectName { get; set; }
        public string? Age { get; set; }
        public string? Sex { get; set; }
        public string? Race { get; set; }
        public string? Description { get; set; }
        public string? LastLocation { get; set; }
        public DateTime? LastSeenDate { get; set; }
 
        public string? VehicleDescription { get; set; }
        public string? LicensePlate { get; set; }
        public string? Weapons { get; set; }
        public string? UniqueFeatures { get; set; }
        public string? SpecialInstructions { get; set; }
        public string? RallyPoint { get; set; }
        public string? RaidAddress { get; set; }
        public string? TeamLeadName { get; set; }
        public string? TeamLeadPhone { get; set; }
        public string? TeamLeadEmail { get; set; }
        public string? TeamLeadNotes { get; set; }
        public required bool RequirePhotoId { get; set; }
        public List<MissionMediaDto>? Medias { get; set; }
    }
}
