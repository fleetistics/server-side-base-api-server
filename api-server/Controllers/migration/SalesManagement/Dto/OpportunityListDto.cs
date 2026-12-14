using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>One page of opportunities.</summary>
	public class OpportunityListDto
	{
		public required List<OpportunityDto> Items { get; set; }
		public required int TotalMatching { get; set; }
		public required int Page { get; set; }
		public required int PageSize { get; set; }
	}
}
