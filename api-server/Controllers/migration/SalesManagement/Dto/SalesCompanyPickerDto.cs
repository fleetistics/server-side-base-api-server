using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>One page of the company picker.</summary>
	public class SalesCompanyPickerDto
	{
		public required List<SalesCompanyDto> Items { get; set; }
		public required bool HasMore { get; set; }
	}
}
