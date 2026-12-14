using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>An opportunity stage with its probability.</summary>
	public class OpportunityStageDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
		/// <summary>0..100, from the stage.</summary>
		public required int Probability { get; set; }
		public required bool IsClosed { get; set; }
		public required bool IsWon { get; set; }
	}
}
