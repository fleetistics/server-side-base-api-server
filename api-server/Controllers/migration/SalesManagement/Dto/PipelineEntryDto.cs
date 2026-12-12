using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>A pipeline entry with the Contacts facts of its company (list row and detail).</summary>
	public class PipelineEntryDto
	{
		public required int Id { get; set; }
		public required int CompanyId { get; set; }
		public required string CompanyName { get; set; }
		public string? City { get; set; }
		public int? ContactUserId { get; set; }
		public string? ContactName { get; set; }
		public string? ContactTitle { get; set; }
		public string? ContactEmail { get; set; }
		public string? ContactPhone { get; set; }
		public int? FleetVehicles { get; set; }
		/// <summary>The Contacts account manager.</summary>
		public int? OwnerUserId { get; set; }
		public string? OwnerName { get; set; }
		public short? LeadSourceId { get; set; }
		public string? LeadSourceName { get; set; }
		public required short StageId { get; set; }
		public required short TemperatureId { get; set; }
		public required decimal EstimatedValue { get; set; }
		/// <summary>Detail only; left out of lists.</summary>
		public string? Notes { get; set; }
		/// <summary>The latest completed Contacts activity the caller may see.</summary>
		public DateTime? LastContactAt { get; set; }
		public required DateTime CreationDate { get; set; }
		/// <summary>The LatestUpdate as .NET ticks, in decimal. Send it back unchanged on PUT.</summary>
		public required string Version { get; set; }
	}
}
