using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The pipeline KPIs and the four board column totals.</summary>
	public class PipelineSummaryDto
	{
		public required int InPipeline { get; set; }
		/// <summary>Estimated value of Prospect and Lead.</summary>
		public required decimal OpenValue { get; set; }
		/// <summary>Hot entries at Prospect or Lead.</summary>
		public required int HotLeads { get; set; }
		/// <summary>Entries at Customer.</summary>
		public required int ActiveCustomers { get; set; }
		/// <summary>Always four rows, by stage id.</summary>
		public required List<PipelineStageTotalDto> Stages { get; set; }
	}
}
