namespace db_model.BillingManagement
{
	/// <summary>The sales tax settings of a seller company, one row.</summary>
	public class BillingTaxSettings
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		/// <summary>Set with the first state switched on and never cleared: from then on the company is on state rules and its single tax rate is not used.</summary>
		public DateTime? StartedAt { get; set; }
		/// <summary>The last time somebody saved the settings.</summary>
		public DateTime? LastConfirmedAt { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One state of a seller. A state without a row is off and has no rate.</summary>
	public class BillingTaxState
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string Code { get; set; } = default!;
		public bool IsOn { get; set; }
		/// <summary>Percent, 0 to 25.</summary>
		public decimal? Rate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The rate of a county, city or ZIP code of a state, typed by the seller.</summary>
	public class BillingTaxLocalRate
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public string State { get; set; } = default!;
		public string Place { get; set; } = default!;
		/// <summary>The place as it is compared: lower case, without "county" and punctuation.</summary>
		public string PlaceKey { get; set; } = default!;
		public decimal Rate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Who saved the settings and accepted responsibility for them. Rows are only added.</summary>
	public class BillingTaxAcknowledgment
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public int UserId { get; set; }
		public DateTime CreationDate { get; set; }
		public string? Ip { get; set; }
		public string TextVersion { get; set; } = default!;
		public string Statement { get; set; } = default!;
		/// <summary>One change a line.</summary>
		public string Changes { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>
	/// The sales tax of one invoice of a company on state rules. The rates stay on the row also while the tax is left off, and a later change of the
	/// settings changes no row. Where a row exists, nothing calculates from the TaxRate of the document.
	/// </summary>
	public class BillingInvoiceTax
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		/// <summary>Null = the state is not known.</summary>
		public string? State { get; set; }
		/// <summary>The local place whose rate is used; null when none.</summary>
		public string? Place { get; set; }
		/// <summary>The state and place a person chose for this invoice; the place "none" means no local tax.</summary>
		public string? ChosenState { get; set; }
		public string? ChosenPlace { get; set; }
		public decimal StateRate { get; set; }
		public decimal LocalRate { get; set; }
		public decimal StateAmount { get; set; }
		public decimal LocalAmount { get; set; }
		/// <summary>The part of the base the local tax leaves out (Florida).</summary>
		public decimal ExcessAmount { get; set; }
		/// <summary>A <see cref="BillingTaxChoice"/>.</summary>
		public short ChoiceId { get; set; }
		/// <summary>A <see cref="BillingTaxReason"/>; none when tax is charged.</summary>
		public short ReasonId { get; set; }
		public bool IsLocalMissing { get; set; }
		public bool IsStateUnknown { get; set; }
		/// <summary>The seller does not charge sales tax in the state of this invoice.</summary>
		public bool IsStateOff { get; set; }
		/// <summary>The quote or order did not mention sales tax.</summary>
		public bool IsQuoteSilent { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public static class BillingTaxChoice
	{
		public const short Automatic = 1;
		public const short Removed = 2;
		public const short Applied = 3;
	}

	public static class BillingTaxReason
	{
		public const short None = 0;
		public const short Exempt = 1;
		public const short ServicesOnly = 2;
		public const short StateOff = 3;
		public const short StateUnknown = 4;
		public const short Removed = 5;
	}

	public static class BillingTaxLimits
	{
		public const decimal RateMax = 25m;
		public const int Place = 100;
		public const int Ip = 64;
		public const int TextVersion = 20;
		public const int Statement = 2000;
		public const int LocalRates = 500;
		/// <summary>Florida: the local tax is due on the first this much of each item, and on the whole price of a service.</summary>
		public const decimal FloridaLocalCap = 5000m;
	}
}
