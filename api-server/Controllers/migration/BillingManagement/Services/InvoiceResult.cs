namespace api_server.BillingManagement
{
	/// <summary>What a call of the invoices, payments, recurring or statement service answered. The controller maps each one to its status and code.</summary>
	public enum InvoiceOutcome
	{
		Done,
		/// <summary>The caller is in the public company. 400 <c>NoCompany</c>.</summary>
		NoCompany,
		/// <summary>A rule only the service can check (dates, line names at Issue, an unknown method). 400 <c>ValidationFailed</c>, keys in Errors.</summary>
		Invalid,
		/// <summary>404 <c>InvoiceNotFound</c> (also another seller's invoice).</summary>
		InvoiceNotFound,
		/// <summary>404 <c>PaymentNotFound</c>.</summary>
		PaymentNotFound,
		/// <summary>404 <c>ChargeNotFound</c>.</summary>
		ChargeNotFound,
		/// <summary>404 <c>OrderNotFound</c>.</summary>
		OrderNotFound,
		/// <summary>404 <c>AccountNotFound</c>: the statement's buyer is not in the seller's book.</summary>
		AccountNotFound,
		/// <summary>400 <c>InvalidBuyer</c>, field BuyerCompanyId.</summary>
		InvalidBuyer,
		/// <summary>400 <c>InvalidContact</c>, field BuyerContactUserId.</summary>
		InvalidContact,
		/// <summary>400 <c>InvalidProduct</c>, fields Lines[i].ProductId.</summary>
		InvalidProduct,
		/// <summary>409 <c>InvoiceStatusChanged</c>.</summary>
		InvoiceStatusChanged,
		/// <summary>409 <c>InvoiceChanged</c>: the Version differs, or the row changed between load and save.</summary>
		InvoiceChanged,
		/// <summary>409 <c>InvoiceHasPayments</c>: void of an invoice with valid payments.</summary>
		InvoiceHasPayments,
		/// <summary>409 <c>AmountExceedsBalance</c>.</summary>
		AmountExceedsBalance,
		/// <summary>409 <c>PaymentStatusChanged</c>: the payment is already void.</summary>
		PaymentStatusChanged,
		/// <summary>409 <c>ReturnPayment</c>: a payment made by a return cannot be voided by hand.</summary>
		ReturnPayment,
		/// <summary>409 <c>PaymentReturned</c>: a return gave this money back, so the payment stays.</summary>
		PaymentReturned,
		/// <summary>409 <c>OrderAlreadyInvoiced</c>.</summary>
		OrderAlreadyInvoiced,
		/// <summary>409 <c>OrderStatusChanged</c>: the order is cancelled.</summary>
		OrderStatusChanged,
		/// <summary>409 <c>OrderNothingToInvoice</c>: the order has no one-time line.</summary>
		OrderNothingToInvoice,
		/// <summary>409 <c>ChargeStatusChanged</c>.</summary>
		ChargeStatusChanged,
		/// <summary>404 <c>JobNotFound</c>.</summary>
		JobNotFound,
		/// <summary>409 <c>JobStep</c>: the job is not at a step that allows the invoice.</summary>
		JobStep,
		/// <summary>409 <c>JobHasInvoice</c>: the job has an invoice that is not void, and no confirmation was sent.</summary>
		JobHasInvoice,
		/// <summary>409 <c>SalesTaxStateUnknown</c>: a draft with no state and no decision is not issued.</summary>
		SalesTaxStateUnknown,
		/// <summary>409 <c>SalesTaxCannotApply</c>: no state, or the state is off.</summary>
		SalesTaxCannotApply,
	}

	public sealed record InvoiceResult<T>(InvoiceOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null, string? Message = null)
	{
		public static InvoiceResult<T> Ok(T value) => new(InvoiceOutcome.Done, value);
		public static InvoiceResult<T> Fail(InvoiceOutcome outcome, IReadOnlyDictionary<string, string[]>? errors = null, string? message = null) => new(outcome, default, errors, message);
	}
}
