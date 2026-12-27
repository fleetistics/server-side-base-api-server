namespace api_server.BillingManagement
{
	/// <summary>What a call of the orders or Quick Order service answered. The controller maps each one to its status and code.</summary>
	public enum OrderOutcome
	{
		Done,
		/// <summary>The caller is in the public company. 400 <c>NoCompany</c>.</summary>
		NoCompany,
		/// <summary>A rule only the service can check (an unknown shipping method, a unit no tier uses). 400 <c>ValidationFailed</c>, keys in Errors.</summary>
		Invalid,
		/// <summary>No such order for this seller. 404 <c>OrderNotFound</c>.</summary>
		OrderNotFound,
		/// <summary>Complete or cancel of an order that is not Open. 409 <c>OrderStatusChanged</c>.</summary>
		OrderStatusChanged,
		/// <summary>The buyer company is not in the seller's book, or is suspended or archived. 400 <c>InvalidBuyer</c>, field BuyerCompanyId.</summary>
		InvalidBuyer,
		/// <summary>The person is not an Active, visible person of the buyer company in the seller's Contacts. 400 <c>InvalidContact</c>, field BuyerContactUserId.</summary>
		InvalidContact,
		/// <summary>A product is not the seller's, does not exist or is inactive. 400 <c>InvalidProduct</c>, keys in Errors.</summary>
		InvalidProduct,
		/// <summary>Quick Order by a company in no book (or a suspended or archived one), or a SellerCompanyId that is not one of its books. 403 <c>NotAnAccount</c>.</summary>
		NotAnAccount,
		/// <summary>The buyer company already has 20 open customer requests with the seller. 409 <c>QuickOrderLimit</c>.</summary>
		QuickOrderLimit,
		/// <summary>Cancel of an order that has an invoice that is not void. 409 <c>OrderInvoiced</c>.</summary>
		OrderInvoiced,
		/// <summary>An order made on Quotes &amp; Orders is changed only there. 409 <c>ManagedInQuotesOrders</c>.</summary>
		ManagedInQuotesOrders,
	}

	public sealed record OrderResult<T>(OrderOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null)
	{
		public static OrderResult<T> Ok(T value) => new(OrderOutcome.Done, value);
		public static OrderResult<T> Fail(OrderOutcome outcome, IReadOnlyDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
	}
}
