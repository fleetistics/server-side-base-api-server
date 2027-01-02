namespace db_model.Notifications
{
	/// <summary>The events a company can be told about. The names live in the portal.</summary>
	public static class NotificationEvent
	{
		/// <summary>A maintenance order was assigned or changed; it goes to the assigned person.</summary>
		public const short Order = 1;
		/// <summary>A service is due or overdue.</summary>
		public const short Maintenance = 2;
		/// <summary>An asset entered or left a geofence.</summary>
		public const short Geofence = 3;
		/// <summary>An asset is not reporting.</summary>
		public const short Silent = 4;
		public const short Max = 4;
		/// <summary>A reminder to return what was checked out. Only of a notice: it has no rule, state or setting.</summary>
		public const short CheckoutReminder = 5;
		/// <summary>A Sales quote was accepted; it goes to its owner. Only of a notice: it has no rule, state or setting.</summary>
		public const short SalesQuoteAccepted = 6;

		/// <summary>Notice-only events: one per page and side, told to those who may open the page.</summary>
		public const short PurchasedQuotes = 7;
		public const short PurchasedInvoices = 8;
		public const short PurchasedOrders = 9;
		public const short CustomerQuotes = 10;
		public const short SalesOrders = 11;
	}

	/// <summary>What was last reported about a service or an asset.</summary>
	public static class NotificationReported
	{
		public const short Due = 1;
		public const short Overdue = 2;
		public const short Silent = 3;
		public const short Max = 3;
	}

	public static class NotificationLimits
	{
		public const int Url = 500;
		public const int Title = 200;
		public const int Problem = 200, Cycle = 100;
		public const int EmailRef = 64;
		public const int TemplateName = 100;
		public const int Subject = 200;
		public const int Text = 2000;
		public const int MinDays = 1, MaxDays = 90, DefaultDays = 3;
	}

	public static class ReminderCategory
	{
		public const short General = 1, Technical = 2, Billing = 3, Hardware = 4, Account = 5, FeatureRequest = 6, Training = 7, Max = 7;
	}
}
