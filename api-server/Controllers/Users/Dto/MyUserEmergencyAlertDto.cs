using System.Diagnostics.CodeAnalysis;
using db_model.UserManagement;

namespace api_server.Users
{
	public class MyUserEmergencyAlertDto
	{
		public MyUserEmergencyAlertDto() { }

		[SetsRequiredMembers]
		public MyUserEmergencyAlertDto(UserEmergencyAlert model)
		{
			CreatedDate = model.CreatedDate;
            GpsDeviceId = model.GpsDeviceId;
			Latitude = model.Location?.Y;
			Longitude = model.Location?.X;
		}

		public required DateTime CreatedDate { get; set; }
		public int? GpsDeviceId { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
	}
}
