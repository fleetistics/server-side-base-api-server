using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>A Contacts company of the caller, for the company picker.</summary>
	public class SalesCompanyDto
	{
		public required int Id { get; set; }
		public required string Name { get; set; }
		public string? City { get; set; }
		public required bool InPipeline { get; set; }
		public short? StageId { get; set; }
	}
}
