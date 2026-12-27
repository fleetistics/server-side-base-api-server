using db_model.Assets;
using db_model.Companies;

namespace db_model.FleetManagement
{
	/// <summary>Money spent for the fleet (Fleet ▸ Expenses). Never deleted. Money is in US dollars.</summary>
	public class FleetExpense
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Per company, from 1001; shown as EXP-1001.</summary>
		public int Number { get; set; }
		/// <summary><see cref="ExpenseCategory"/>.</summary>
		public short CategoryId { get; set; }
		public DateOnly ExpenseDate { get; set; }
		public string Item { get; set; } = default!;
		public string? Vendor { get; set; }
		public string? Job { get; set; }
		public decimal Amount { get; set; }
		public decimal Tip { get; set; }
		public decimal Tax { get; set; }
		/// <summary>Amount + Tip + Tax, set by the server.</summary>
		public decimal Total { get; set; }
		/// <summary>Only for the mileage category.</summary>
		public decimal? Miles { get; set; }
		/// <summary>The rate per mile when the expense became a mileage expense; a later change of the setting does not touch it.</summary>
		public decimal? MileageRate { get; set; }
		/// <summary><see cref="ExpenseKind"/>.</summary>
		public short KindId { get; set; }
		public bool IsReimbursable { get; set; }
		public string? Notes { get; set; }
		/// <summary><see cref="ExpenseStatus"/>.</summary>
		public short StatusId { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>Null while awaiting, and for an expense approved on entry.</summary>
		public int? DecidedByUserId { get; set; }
		public DateTime? DecidedDate { get; set; }
		public string? Reason { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
	}
}
