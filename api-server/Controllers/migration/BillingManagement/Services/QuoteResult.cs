namespace api_server.BillingManagement
{
	/// <summary>What a call of the quotes service answered. The controller maps each one to its status and code.</summary>
	public enum QuoteOutcome
	{
		Done,
		/// <summary>The caller is in the public company. 400 <c>NoCompany</c>.</summary>
		NoCompany,
		/// <summary>A rule only the service can check (a LineId that is not a line of this quote). 400 <c>ValidationFailed</c>, keys in Errors.</summary>
		Invalid,
		/// <summary>No such quote for this seller (also another seller's quote, or a document that is not a quote). 404 <c>QuoteNotFound</c>.</summary>
		QuoteNotFound,
		/// <summary>The buyer contact is not one the caller can bill. 400 <c>InvalidBuyer</c>, field BuyerContactUserId.</summary>
		InvalidBuyer,
		/// <summary>A line's product is not the seller's, does not exist or is inactive. 400 <c>InvalidProduct</c>, fields Lines[i].ProductId.</summary>
		InvalidProduct,
		/// <summary>Edit or send of a quote that is not a draft, or decline of one that is not sent. 409 <c>QuoteStatusChanged</c>.</summary>
		QuoteStatusChanged,
		/// <summary>The Version differs from the stored one, or the row changed between load and save. 409 <c>QuoteChanged</c>.</summary>
		QuoteChanged,
		/// <summary>A quote made on Quotes &amp; Orders is changed only there. 409 <c>ManagedInQuotesOrders</c>.</summary>
		ManagedInQuotesOrders,
	}

	public sealed record QuoteResult<T>(QuoteOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null)
	{
		public static QuoteResult<T> Ok(T value) => new(QuoteOutcome.Done, value);
		public static QuoteResult<T> Fail(QuoteOutcome outcome, IReadOnlyDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
	}
}
