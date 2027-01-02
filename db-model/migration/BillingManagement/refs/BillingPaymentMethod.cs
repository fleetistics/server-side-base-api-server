namespace db_model.BillingManagement
{
	/// <summary>How a payment was made. The portal only records payments; no card is ever charged.</summary>
	public class BillingPaymentMethod
	{
		public const short Check = 1;
		public const short Cash = 2;
		public const short Ach = 3;
		public const short Card = 4;
		public const short Other = 5;
		/// <summary>Set by the system when an invoice of a sales order is issued; never chosen by hand and not money received.</summary>
		public const short AccountCredit = 6;
		public const short Wire = 7;
		/// <summary>Set by the system when a return is settled: it lowers the open balance, is never chosen by hand and is not money received.</summary>
		public const short Return = 8;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
