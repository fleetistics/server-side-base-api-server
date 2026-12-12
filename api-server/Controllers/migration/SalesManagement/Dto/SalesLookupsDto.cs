using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The reference lists of the Sales pages. Lead sources and owners come from the Contacts lookups.</summary>
	public class SalesLookupsDto
	{
		public required List<PipelineStageDto> Stages { get; set; }
		public required List<api_server.Controllers.Contacts.Dto.LookupItemDto> Temperatures { get; set; }
		public required List<OpportunityStageDto> OpportunityStages { get; set; }
	}
}
