using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>Count and value of one stage.</summary>
	public class PipelineStageTotalDto
	{
		public required short StageId { get; set; }
		public required int Count { get; set; }
		public required decimal Value { get; set; }
	}
}
