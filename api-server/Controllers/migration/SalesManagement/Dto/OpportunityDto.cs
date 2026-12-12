using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>An opportunity (list row, and the answer of create and put).</summary>
	public class OpportunityDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public required int CompanyId { get; set; }
		public required string CompanyName { get; set; }
		/// <summary>True (badge Lead) when the company is in the pipeline at Prospect or Lead; otherwise Org.</summary>
		public required bool IsPipelineLead { get; set; }
		public required short StageId { get; set; }
		public required int Probability { get; set; }
		public required decimal Amount { get; set; }
		public required DateOnly CloseDate { get; set; }
		public required int OwnerUserId { get; set; }
		public required string OwnerName { get; set; }
		public required List<OpportunityProductDto> Products { get; set; }
		public DateTime? ClosedAt { get; set; }
		public required DateTime CreationDate { get; set; }
		public required string Version { get; set; }
	}
}
