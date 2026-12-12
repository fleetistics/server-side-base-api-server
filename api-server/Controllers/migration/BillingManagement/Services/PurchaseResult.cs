namespace api_server.BillingManagement
{
	/// <summary>What a call of a buyer-side service answered. Its own enum, so the other controllers' Failure switches stay as they are. The controller maps each one to its status and code.</summary>
	public enum PurchaseOutcome
	{
		Done,
		/// <summary>400 <c>NoCompany</c>: the caller is in the public company (statement and subscription).</summary>
		NoCompany,
		/// <summary>400 <c>ValidationFailed</c>, keys in Errors.</summary>
		Invalid,
		/// <summary>404 <c>QuoteNotFound</c> (also another buyer's quote and a draft that is not the buyer's request).</summary>
		QuoteNotFound,
		/// <summary>404 <c>OrderNotFound</c>.</summary>
		OrderNotFound,
		/// <summary>404 <c>InvoiceNotFound</c> (also a draft and a never-issued void invoice).</summary>
		InvoiceNotFound,
		/// <summary>404 <c>SellerNotFound</c>: the caller is not in that seller's book.</summary>
		SellerNotFound,
	}

	public sealed record PurchaseResult<T>(PurchaseOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null)
	{
		public static PurchaseResult<T> Ok(T value) => new(PurchaseOutcome.Done, value);
		public static PurchaseResult<T> Fail(PurchaseOutcome outcome, IReadOnlyDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
	}
}
