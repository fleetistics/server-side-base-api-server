namespace db_model.Inventory
{
	public static class CheckoutReminderLimits
	{
		public const int DefaultDaysBefore = 2;
		/// <summary>How many days before the due date the reminders may start.</summary>
		public static readonly short[] DaysBefore = [1, 2, 3, 7];
	}

	/// <summary>The reminder of one check-out; one without a row has reminders off.</summary>
	public class StockCheckoutReminder
	{
		public int Id { get; set; }
		public int CheckoutId { get; set; }
		public int CompanyId { get; set; }
		public bool IsOn { get; set; }
		public short DaysBefore { get; set; }
		/// <summary>The company's day of the latest reminder, automatic or by a button.</summary>
		public DateOnly? LastDay { get; set; }
		/// <summary>The portal's address, for the link of the email.</summary>
		public string? PortalUrl { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Which check-outs a reminder notice was about.</summary>
	public class StockCheckoutNotice
	{
		public int NoticeId { get; set; }
		public int CheckoutId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
