using System.Diagnostics.CodeAnalysis;
using db_model.Gps;

namespace api_server.BusinessLogic.Dto
{
    public class MobileGpsDeviceDto
    {
        public MobileGpsDeviceDto() { }

        [SetsRequiredMembers]
        public MobileGpsDeviceDto(GpsDevice model)
        {
            Id = model.Id;
            UserId = model.UserId!.Value;
            Name = model.Name;
        }

        public required int Id { get; set; }
        public required int UserId { get; set; }

        public string? Name { get; set; }
    }
}
