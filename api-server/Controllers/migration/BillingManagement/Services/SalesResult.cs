namespace api_server.BillingManagement
{
	/// <summary>What a call of Quotes &amp; Orders answered. The controllers map each one to its status and code.</summary>
	public enum SalesOutcome
	{
		Done,
		/// <summary>400 <c>ValidationFailed</c>, keys in Errors.</summary>
		Invalid,
		/// <summary>404 <c>QuoteNotFound</c>: no such quote for this company, or one made on the old Billing pages.</summary>
		QuoteNotFound,
		/// <summary>404 <c>LineNotFound</c>.</summary>
		LineNotFound,
		/// <summary>409 <c>QuoteStatusChanged</c>.</summary>
		StatusChanged,
		/// <summary>409 <c>QuoteChanged</c>: the version differs.</summary>
		Changed,
		/// <summary>409 <c>PricesChanged</c>: the server's figures differ from the ones on the screen.</summary>
		PricesChanged,
		/// <summary>409 <c>QuantitiesDiffer</c>: the texts are in Message.</summary>
		QuantitiesDiffer,
		/// <summary>409 <c>CannotSend</c>: the texts are in Message.</summary>
		CannotSend,
		/// <summary>409 <c>NoChange</c>: a revision that changes nothing.</summary>
		NoChange,
		/// <summary>409 <c>OrderStatusChanged</c>.</summary>
		OrderStatusChanged,
		/// <summary>409 <c>OrderInvoiced</c>.</summary>
		OrderInvoiced,
		/// <summary>409 <c>OrderShipped</c>: something of the order is already shipped.</summary>
		OrderShipped,
		/// <summary>404 <c>ShipmentNotFound</c>.</summary>
		ShipmentNotFound,
		/// <summary>409 <c>ShipmentDelivered</c>: something of it was delivered, so it can't be cancelled.</summary>
		ShipmentDelivered,
		/// <summary>409 <c>TooManyPhotos</c>.</summary>
		TooManyPhotos,
		/// <summary>400 <c>FileRejected</c>: empty, too large or not a JPEG, PNG or WebP picture.</summary>
		FileRejected,
		/// <summary>503 <c>FileStorageUnavailable</c>.</summary>
		FileStorageUnavailable,
		/// <summary>409 <c>ContentChanged</c>: a stored copy no longer matches its SHA-256.</summary>
		ContentChanged,
		// Signing, the customer's side.
		/// <summary>409 <c>QuoteRevised</c>.</summary>
		Revised,
		/// <summary>409 <c>QuoteExpired</c>.</summary>
		Expired,
		/// <summary>409 <c>QuoteWithdrawn</c>.</summary>
		Withdrawn,
		/// <summary>409 <c>CreditUnavailable</c>: the credit set aside for the quote is gone.</summary>
		CreditUnavailable,
		/// <summary>409 <c>QuoteAlreadyAnswered</c>.</summary>
		AlreadyAnswered,
	}

	public sealed record SalesResult<T>(SalesOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static SalesResult<T> Ok(T value) => new(SalesOutcome.Done, value);
		public static SalesResult<T> Fail(SalesOutcome outcome, string? message = null, IReadOnlyDictionary<string, string[]>? errors = null) => new(outcome, default, errors, message);
	}
}
