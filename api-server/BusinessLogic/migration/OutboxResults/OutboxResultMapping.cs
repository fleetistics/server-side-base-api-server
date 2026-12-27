using db_model.ScheduledReports;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;

namespace api_server.OutboxResults
{
	/// <summary>What an outbox row of an email says about the email, for the areas that keep the state of their own emails.</summary>
	public static class OutboxResultMapping
	{
		/// <summary>
		/// The state as <c>ReportEmailStatus</c>, a plain reason for a failure (the mail server's text may hold an address) and whether it is certain
		/// that nothing went out, so that the email may be sent again.
		/// </summary>
		public static (short Status, string? Problem, bool NotSent) Of(byte state, string? resultStatus, string? errorKind) => state switch
		{
			OutboxState.Pending => (ReportEmailStatus.Sending, null, false),
			OutboxState.Submitted => (ReportEmailStatus.Accepted, null, false),
			OutboxState.Completed when resultStatus == ResultStatuses.Sent => (ReportEmailStatus.Sent, null, false),
			OutboxState.Completed when errorKind == ErrorKinds.DestinationInvalid => (ReportEmailStatus.Failed, "The address does not accept email.", false),
			OutboxState.Completed when resultStatus is ResultStatuses.Failed or ResultStatuses.Expired => (ReportEmailStatus.Failed, "The email could not be delivered.", true),
			OutboxState.Rejected => (ReportEmailStatus.Failed, "The email service refused the message.", true),
			OutboxState.Expired => (ReportEmailStatus.Failed, "The message could not be sent in time.", true),
			_ => (ReportEmailStatus.Failed, "The result is not known.", false),
		};
	}
}
