using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>One page of pipeline entries.</summary>
	public class PipelineListDto
	{
		public required List<PipelineEntryDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
	}
}
