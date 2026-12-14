using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>A new Contacts company and its primary contact person, created with the lead. No attribute checks: every rule is in SalesRules.</summary>
	public class PipelineNewCompanyDto
	{
		public string? Name { get; set; }
		public string? ContactFirstName { get; set; }
		public string? ContactLastName { get; set; }
		public string? ContactTitle { get; set; }
		public string? ContactEmail { get; set; }
		public string? ContactPhone { get; set; }
		public string? City { get; set; }
		public int? FleetVehicles { get; set; }
		public int? OwnerUserId { get; set; }
		public short? LeadSourceId { get; set; }
	}
}
