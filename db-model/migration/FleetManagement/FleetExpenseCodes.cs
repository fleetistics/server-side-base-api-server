namespace db_model.FleetManagement
{
	/// <summary>Expense category ids, in the order of the design.</summary>
	public static class ExpenseCategory
	{
		/// <summary>Costs that a work order or a fuel card transaction can also hold.</summary>
		public const short Fuel = 1, MaintenanceAndRepair = 2, Parts = 3, Tires = 4;
		public const short Mileage = 13;
		public const short Max = 14;

		/// <summary>Names by id, from 1.</summary>
		public static readonly IReadOnlyList<string> Names =
		[
			"Fuel", "Maintenance & repair", "Parts", "Tires", "Insurance", "Registration & permits", "Tolls & parking", "Loan payment", "Lease / rental payment",
			"Supplies", "Meal", "Lodging", "Mileage", "Other",
		];
	}

	public static class ExpenseKind
	{
		public const short WorkRelated = 1;
		public const short Personal = 2;
		public const short Max = 2;
	}

	public static class ExpenseStatus
	{
		public const short Awaiting = 1;
		public const short Approved = 2;
		public const short Rejected = 3;
		public const short Max = 3;
	}

	public static class ExpenseChangeKind
	{
		public const short Created = 1;
		public const short Status = 2;
		public const short Total = 3;
		public const short Assets = 4;
		public const short Max = 4;
	}

	public static class ExpenseLimits
	{
		public const int Text = 200;
		public const int Notes = 2000;
		public const int Reason = 500;
		public const decimal MaxMoney = 9_999_999.99m;
		public const decimal MaxMiles = 99_999.99m;
		public const int Assets = 500;
		public const int Files = 10;
		public const int FileBytes = 10 * 1024 * 1024;
		public const int FileName = 80;
		public const int ContentType = 100;
		public const int PageSize = 100;
		public const int MinYear = 1990;
		public const int FirstNumber = 1001;
	}
}
