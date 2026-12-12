using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The answer of a board move.</summary>
	public class PipelineStageMovedDto
	{
		public required int Id { get; set; }
		public required short StageId { get; set; }
		public required string Version { get; set; }
	}
}
