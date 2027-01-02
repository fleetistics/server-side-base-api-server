namespace api_server.BillingManagement
{
	public enum ReturnOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c>.</summary>
		Invalid,
		/// <summary>404 <c>OrderNotFound</c>.</summary>
		OrderNotFound,
		/// <summary>404 <c>ReturnNotFound</c>.</summary>
		ReturnNotFound,
		/// <summary>409 <c>ReturnChanged</c>: the version, the step or the money differs from what was on the screen.</summary>
		Changed,
		/// <summary>409 <c>InvoiceNotIssued</c>.</summary>
		InvoiceNotIssued,
		/// <summary>409 <c>StockRefused</c>: the chosen stock item cannot take the units.</summary>
		StockRefused,
	}

	public sealed record ReturnResult<T>(ReturnOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static ReturnResult<T> Ok(T value) => new(ReturnOutcome.Done, value);
		public static ReturnResult<T> Fail(ReturnOutcome outcome, string? message = null) => new(outcome, Message: message);
		public static ReturnResult<T> Invalid(string field, string text) => new(ReturnOutcome.Invalid, default, new Dictionary<string, string[]> { [field] = [text] });
		public static ReturnResult<T> Invalid(Dictionary<string, string[]> errors) => new(ReturnOutcome.Invalid, default, errors);
	}
}
