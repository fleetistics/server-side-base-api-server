namespace db_model.FieldApp
{
	/// <summary>Who in the portal saw an emergency alert first, and when. At most one per alert; the alert itself is not changed.</summary>
	public class FieldAlertAcknowledgement
	{
		public int UserEmergencyAlertId { get; set; }
		public int UserId { get; set; }
		public DateTime Date { get; set; }
	}
}
