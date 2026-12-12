using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The KPIs of all the caller's opportunities. The win rate is computed on read.</summary>
	public class OpportunitySummaryDto
	{
		public required int OpenCount { get; set; }
		public required decimal OpenValue { get; set; }
		/// <summary>Sum of amount times probability of the open ones.</summary>
		public required decimal WeightedValue { get; set; }
		public required int WonCount { get; set; }
		public required int LostCount { get; set; }
		public required int AllCount { get; set; }
		/// <summary>Won / (Won + Lost), 0..1 to 4 decimals; absent when nothing is closed.</summary>
		public decimal? WinRate { get; set; }
	}
}
