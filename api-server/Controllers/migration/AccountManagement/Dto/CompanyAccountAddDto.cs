using System.ComponentModel.DataAnnotations;

namespace api_server.AccountManagement
{
	/// <summary>Adds a company to the caller's book.</summary>
	public class CompanyAccountAddDto
	{
		/// <summary>The company to add, 1 or more. A missing property is 0 and is refused.</summary>
		[Range(1, int.MaxValue)]
		public int CompanyId { get; set; }
	}
}
