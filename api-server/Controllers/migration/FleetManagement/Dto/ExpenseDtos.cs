using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	public class ExpenseRowDto
	{
		public int Id { get; set; }
		/// <summary>Shown as EXP-number.</summary>
		public int Number { get; set; }
		public short CategoryId { get; set; }
		public DateOnly ExpenseDate { get; set; }
		public required string Item { get; set; }
		public string? Vendor { get; set; }
		public string? Job { get; set; }
		public decimal Amount { get; set; }
		public decimal Tip { get; set; }
		public decimal Tax { get; set; }
		public decimal Total { get; set; }
		/// <summary>The part of the total of the asset filtered by; null without that filter.</summary>
		public decimal? Share { get; set; }
		public short KindId { get; set; }
		public bool IsReimbursable { get; set; }
		public short StatusId { get; set; }
		public string? Reason { get; set; }
		public string? CreatedByName { get; set; }
		public required List<string> AssetCodes { get; set; }
		public required string Version { get; set; }
	}

	public class ExpensePageDto
	{
		public required List<ExpenseRowDto> Items { get; set; }
		public int TotalMatching { get; set; }
	}

	public class ExpenseExportDto
	{
		public required List<ExpenseRowDto> Items { get; set; }
	}

	public class ExpenseCategorySumDto
	{
		public short CategoryId { get; set; }
		public decimal Total { get; set; }
	}

	public class ExpenseSummaryDto
	{
		/// <summary>The whole company, whatever the filters; rejected ones are not counted.</summary>
		public decimal MonthTotal { get; set; }
		public int AwaitingCount { get; set; }
		public decimal AwaitingTotal { get; set; }
		/// <summary>Approved and reimbursable, in the filters.</summary>
		public decimal ReimbursableApproved { get; set; }
		/// <summary>In the filters, without rejected ones.</summary>
		public decimal Spend { get; set; }
		public int SpendCount { get; set; }
		/// <summary>Largest first.</summary>
		public required List<ExpenseCategorySumDto> Categories { get; set; }
	}

	public class ExpenseAssetDto
	{
		public int AssetId { get; set; }
		public string? AssetCode { get; set; }
		public decimal Share { get; set; }
	}

	public class ExpenseFileDto
	{
		public int Id { get; set; }
		/// <summary>1 picture, 3 PDF.</summary>
		public short KindId { get; set; }
		public required string Name { get; set; }
		public required string ContentType { get; set; }
		public long SizeBytes { get; set; }
	}

	public class ExpenseChangeDto
	{
		/// <summary>1 created, 2 status, 3 total, 4 assets.</summary>
		public short KindId { get; set; }
		public short? FromStatusId { get; set; }
		public short? ToStatusId { get; set; }
		public decimal? FromTotal { get; set; }
		public decimal? ToTotal { get; set; }
		public required List<string> AddedAssets { get; set; }
		public required List<string> RemovedAssets { get; set; }
		public string? Reason { get; set; }
		public string? UserName { get; set; }
		public DateTime ChangedDate { get; set; }
	}

	public class ExpenseDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public short CategoryId { get; set; }
		public DateOnly ExpenseDate { get; set; }
		public required string Item { get; set; }
		public string? Vendor { get; set; }
		public string? Job { get; set; }
		public decimal Amount { get; set; }
		public decimal Tip { get; set; }
		public decimal Tax { get; set; }
		public decimal Total { get; set; }
		public decimal? Miles { get; set; }
		public decimal? MileageRate { get; set; }
		public short KindId { get; set; }
		public bool IsReimbursable { get; set; }
		public string? Notes { get; set; }
		public short StatusId { get; set; }
		public string? CreatedByName { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Null while awaiting and for an expense approved on entry.</summary>
		public string? DecidedByName { get; set; }
		public DateTime? DecidedDate { get; set; }
		public string? Reason { get; set; }
		public required List<ExpenseAssetDto> Assets { get; set; }
		public required List<ExpenseFileDto> Files { get; set; }
		public required List<ExpenseChangeDto> History { get; set; }
		public required string Version { get; set; }
	}

	/// <summary>A new expense. The server calculates the total. Mileage takes Miles and no Amount; every other category takes Amount and no Miles.</summary>
	public class ExpenseCreateDto : IValidatableObject
	{
		public short? CategoryId { get; set; }
		public DateOnly? ExpenseDate { get; set; }
		public string? Item { get; set; }
		public string? Vendor { get; set; }
		public string? Job { get; set; }
		public decimal? Amount { get; set; }
		public decimal? Tip { get; set; }
		public decimal? Tax { get; set; }
		public decimal? Miles { get; set; }
		public short? KindId { get; set; }
		public bool IsReimbursable { get; set; }
		public string? Notes { get; set; }
		public List<int>? AssetIds { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ExpenseRules.Validate(this);
	}

	/// <summary>Changes the fields that are sent. A rejected expense is submitted again by any save.</summary>
	public class ExpensePatchDto : IValidatableObject
	{
		public string? Version { get; set; }
		public Optional<short> CategoryId { get; set; }
		public Optional<DateOnly> ExpenseDate { get; set; }
		public Optional<string> Item { get; set; }
		public Optional<string?> Vendor { get; set; }
		public Optional<string?> Job { get; set; }
		public Optional<decimal?> Amount { get; set; }
		public Optional<decimal?> Tip { get; set; }
		public Optional<decimal?> Tax { get; set; }
		public Optional<decimal?> Miles { get; set; }
		public Optional<short> KindId { get; set; }
		public Optional<bool> IsReimbursable { get; set; }
		public Optional<string?> Notes { get; set; }
		public Optional<List<int>?> AssetIds { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ExpenseRules.Validate(this);
	}

	public class ExpenseDecisionDto : IValidatableObject
	{
		public string? Version { get; set; }
		/// <summary>Required to reject.</summary>
		public string? Reason { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => ExpenseRules.Validate(this);
	}
}
