using System.ComponentModel.DataAnnotations;

namespace api_server.BillingManagement
{
	public class SalesTaxSettingsDto
	{
		[Required] public string CompanyName { get; set; } = "";
		/// <summary>The words a person agrees to with a save.</summary>
		[Required] public string Statement { get; set; } = "";
		[Required] public string TextVersion { get; set; } = "";
		/// <summary>Sent back with the save; a different value means somebody else saved meanwhile.</summary>
		public long Version { get; set; }
		/// <summary>A state has been switched on once: the company is on state rules for good.</summary>
		public bool Started { get; set; }
		public DateTime? LastConfirmedAt { get; set; }
		[Required] public List<SalesTaxStateDto> States { get; set; } = [];
		[Required] public List<SalesTaxPlaceDto> Places { get; set; } = [];
	}

	public class SalesTaxStateDto
	{
		[Required] public string Code { get; set; } = "";
		[Required] public string Name { get; set; } = "";
		public bool HasLocal { get; set; }
		public bool IsOn { get; set; }
		public decimal? Rate { get; set; }
	}

	public class SalesTaxPlaceDto
	{
		[Required] public string State { get; set; } = "";
		[Required] public string Place { get; set; } = "";
		public decimal Rate { get; set; }
	}

	public class SalesTaxSaveDto
	{
		public long Version { get; set; }
		public bool Agreed { get; set; }
		[Required, MaxLength(20)] public string TextVersion { get; set; } = "";
		/// <summary>The states the page changed or shows; a stored state that is not listed stays as it is.</summary>
		[Required, MaxLength(60)] public List<SalesTaxStateSaveDto> States { get; set; } = [];
		/// <summary>All local rates: a stored one that is not listed is removed.</summary>
		[Required, MaxLength(500)] public List<SalesTaxPlaceDto> Places { get; set; } = [];
	}

	public class SalesTaxStateSaveDto
	{
		[Required] public string Code { get; set; } = "";
		public bool IsOn { get; set; }
		public decimal? Rate { get; set; }
	}

	public class SalesTaxLogDto
	{
		public int Total { get; set; }
		[Required] public List<SalesTaxLogRowDto> Rows { get; set; } = [];
	}

	public class SalesTaxLogRowDto
	{
		public int Id { get; set; }
		public DateTime At { get; set; }
		[Required] public string UserName { get; set; } = "";
		public int UserId { get; set; }
		public string? Ip { get; set; }
		[Required] public string TextVersion { get; set; } = "";
		[Required] public List<string> Changes { get; set; } = [];
	}

	public class SalesTaxReportQuery
	{
		/// <summary>last-month, q1, q2, q3, q4, this-year (default, also for an unknown value) or ytd.</summary>
		public string? Period { get; set; }
		/// <summary>The year of a quarter; this year when missing or out of range.</summary>
		public int? Year { get; set; }
		public string? Search { get; set; }
		public int? Page { get; set; }
		/// <summary>Every row, for a file of everything found.</summary>
		public bool All { get; set; }
	}

	public class SalesTaxReportDto
	{
		[Required] public string CompanyName { get; set; } = "";
		[Required] public string Period { get; set; } = "";
		public int Year { get; set; }
		public DateOnly From { get; set; }
		public DateOnly To { get; set; }
		public int Total { get; set; }
		public int PageSize { get; set; }
		public decimal InvoiceTotal { get; set; }
		public decimal SalesTax { get; set; }
		[Required] public List<SalesTaxReportRowDto> Rows { get; set; } = [];
	}

	public class SalesTaxReportRowDto
	{
		public int InvoiceId { get; set; }
		public DateOnly Date { get; set; }
		[Required] public string Number { get; set; } = "";
		[Required] public string CompanyName { get; set; } = "";
		public string? State { get; set; }
		public decimal InvoiceTotal { get; set; }
		/// <summary>Null on an invoice made without state rules.</summary>
		public decimal? StateTax { get; set; }
		public decimal? LocalTax { get; set; }
		public decimal SalesTax { get; set; }
	}
}
