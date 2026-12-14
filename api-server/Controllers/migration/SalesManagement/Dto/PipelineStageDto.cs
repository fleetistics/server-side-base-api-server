using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>A pipeline stage of the lookups.</summary>
	public class PipelineStageDto
	{
		public required short Id { get; set; }
		public required string Name { get; set; }
		/// <summary>Prospect and Lead are open.</summary>
		public required bool IsOpen { get; set; }
	}
}
