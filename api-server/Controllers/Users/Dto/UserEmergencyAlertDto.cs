using System.Diagnostics.CodeAnalysis;
using db_model.UserManagement;

namespace api_server.Users
{
	public class UserEmergencyAlertDto
	{
		public UserEmergencyAlertDto() { }

		[SetsRequiredMembers]
		public UserEmergencyAlertDto(UserEmergencyAlert model)
		{
			Id = model.Id;
			UserId = model.UserId;
			GpsDeviceId = model.GpsDeviceId;
			CreatedDate = model.CreatedDate;
			CompletedDate = model.CompletedDate;
			Latitude = model.Location?.Y;
			Longitude = model.Location?.X;
			//CompleteLatitude = model.CompleteLatitude;
			//CompleteLongitude = model.CompleteLongitude;
			StatusId = model.StatusId;
			LatestUpdate = model.LatestUpdate;
		}

		public required int Id { get; set; }
		public required int UserId { get; set; }
		public int? GpsDeviceId { get; set; }
		public required DateTime CreatedDate { get; set; }
		public DateTime? CompletedDate { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		//public double? CompleteLatitude { get; set; }
		//public double? CompleteLongitude { get; set; }
		public required short StatusId { get; set; }
		public required DateTime LatestUpdate { get; set; }
	}
}
