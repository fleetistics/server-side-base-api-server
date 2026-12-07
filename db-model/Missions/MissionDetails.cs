using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.Missions
{
    public class MissionDetails
    {
        public int MissionId { get; set; }

        public string? IncidentName { get; set; }

        public string? Notes { get; set; }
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
        /// <summary>When true, members joining the mission must upload a photo ID.</summary>
        public bool RequirePhotoId { get; set; }
        public DateTime LatestUpdate { get; set; }

        public List<MissionUploadedMedia> Medias { get; set; } = new List<MissionUploadedMedia>();
		//public Team Team { get; set; }
	}
}
