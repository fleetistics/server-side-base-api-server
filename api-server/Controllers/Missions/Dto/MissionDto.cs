using System.Diagnostics.CodeAnalysis;
using db_model.Missions;

namespace api_server.Missions
{
    public class MissionDto
    {
        public MissionDto() { }

        [SetsRequiredMembers]
        public MissionDto(Mission model)
        {
            Id = model.Id;
            CreatorUserId = model.CreatorUserId;
            CompanyId = model.CompanyId;
            Name = model.Name;
            StatusId = model.StatusId;
            CreatedDate = model.CreatedDate;
            ClosedDate = model.ClosedDate;
            JoinKey = model.JoinKey;
            JoinQrCode = model.JoinQrCode;
            ExpirationDate = model.ExpirationDate;
            ExpirationPeriodHours = model.ExpirationPeriodHours;
        }

        public int? Id { get; set; }
        public required int CreatorUserId { get; set; }
        public int? CompanyId { get; set; }
        public required string Name { get; set; }
        public short? StatusId { get; set; }
        public required DateTime CreatedDate { get; set; }
        public DateTime? ClosedDate { get; set; }
        public short? ExpirationPeriodHours { get; set; }
        public DateTime? ExpirationDate { get; set; }
        public string? JoinKey { get; set; }
        public string? JoinQrCode { get; set; }
    }
}
