using System.Diagnostics.CodeAnalysis;
using db_model.UserManagement;

namespace api_server.Users
{
	public class ActiveUserEmergencyAlertDto
	{
		public ActiveUserEmergencyAlertDto() { }

		[SetsRequiredMembers]
		public ActiveUserEmergencyAlertDto(UserEmergencyAlert model)
		{
			UserId = model.UserId;
            GpsDeviceId = model.GpsDeviceId;
			CreatedDate = model.CreatedDate;
			Latitude = model.Location?.Y;
			Longitude = model.Location?.X;
		}
        public required int UserId { get; set; }
        public int? GpsDeviceId { get; set; }
        public required DateTime CreatedDate { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
	}
}
