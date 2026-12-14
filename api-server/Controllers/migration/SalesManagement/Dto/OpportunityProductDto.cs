using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>A product linked to an opportunity.</summary>
	public class OpportunityProductDto
	{
		public required int ProductId { get; set; }
		public required string Sku { get; set; }
		public required string Name { get; set; }
	}
}
