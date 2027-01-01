namespace api_server.FleetManagement
{
	public class FuelSpendWeekDto
	{
		/// <summary>The first of the seven days, counted from the first day of the period.</summary>
		public DateOnly From { get; set; }
		public decimal Amount { get; set; }
	}

	public class FuelSpendDispositionDto
	{
		public short DispositionId { get; set; }
		public int Transactions { get; set; }
		public decimal Amount { get; set; }
	}

	public class FuelSpendDriverDto
	{
		/// <summary>"No driver" for transactions without a name, "Others" for all below the ten highest.</summary>
		public required string Name { get; set; }
		public int Transactions { get; set; }
		public decimal Amount { get; set; }
	}

	/// <summary>The fuel card spending of a period. Amounts are fuel, DEF and non-fuel together where nothing else is said.</summary>
	public class FuelSpendSummaryDto
	{
		public DateOnly From { get; set; }
		public DateOnly To { get; set; }
		public int Transactions { get; set; }
		public decimal FuelAmount { get; set; }
		public decimal DefAmount { get; set; }
		public decimal NonFuelAmount { get; set; }
		public decimal TotalAmount { get; set; }
		/// <summary>Transactions with a fuel volume above 0, and that volume.</summary>
		public int FillUps { get; set; }
		public decimal FillUpLitres { get; set; }
		public decimal FraudAmount { get; set; }
		public required List<FuelSpendWeekDto> Weeks { get; set; }
		/// <summary>Every disposition, also those without a transaction.</summary>
		public required List<FuelSpendDispositionDto> Dispositions { get; set; }
		public required List<FuelSpendDriverDto> Drivers { get; set; }
	}
}
