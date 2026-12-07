using System.Diagnostics.CodeAnalysis;
using db_model.Team;

namespace api_server.Controllers.Teams.Dto
{
    public class TeamActivityDto
    {
        public TeamActivityDto() { }

        [SetsRequiredMembers]
        public TeamActivityDto(TeamActivity model)
        {
            Id = model.Id;
            //TeamId = model.TeamId;
            Date = model.Date;
            UserId = model.UserId;
            ActivityTypeId = model.ActivityTypeId;
            Latitude = model.Location?.Y;
            Longitude = model.Location?.X;
            Message = model.Message;
        }

        public required int Id { get; set; }
        //public int TeamId { get; set; }
        public required DateTime Date { get; set; }
        public int? UserId { get; set; }
        public required short ActivityTypeId { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Message { get; set; }
        public short? UserReadStatusId { get; set; }
    }
}
