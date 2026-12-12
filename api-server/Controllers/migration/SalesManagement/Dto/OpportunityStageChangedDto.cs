using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The answer of a stage change.</summary>
	public class OpportunityStageChangedDto
	{
		public required int Id { get; set; }
		public required short StageId { get; set; }
		public required int Probability { get; set; }
		public DateTime? ClosedAt { get; set; }
		public required string Version { get; set; }
	}
}
