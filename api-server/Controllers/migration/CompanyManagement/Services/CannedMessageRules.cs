using db_model.CompanyManagement;
using Npgsql;

namespace api_server.CompanyManagement
{
	public static class CannedMessageRules
	{
		/// <summary>The six messages of the design (<c>DEFAULT_CANNED</c> in the prototype's messaging-store.jsx), in its order. "Add suggested messages" adds the ones the company lacks.</summary>
		public static readonly IReadOnlyList<(string Title, string Message)> Defaults =
		[
			("Return to depot", "Please return to the depot when you complete the current stop."),
			("Call dispatch", "Please call dispatch as soon as it is safe to do so."),
			("Take 30-min break", "You are clear to take a 30-minute break. Resume route when ready."),
			("Refuel now", "Fuel level is low. Please refuel at the nearest approved station."),
			("Service alert", "A service alert is active on your asset. Avoid heavy load and contact maintenance."),
			("Customer waiting", "Customer is on-site waiting for arrival. Please update ETA in CrewChief."),
		];

		/// <summary>The outcome a violated constraint stands for on a write of a canned message; null for any other database error (it stays a 500).</summary>
		public static CompanyManagementOutcome? MapConstraint(PostgresException pg) => (pg.SqlState, pg.ConstraintName) switch
		{
			(PostgresErrorCodes.UniqueViolation, "UX_cmp_canned_message_title") => CompanyManagementOutcome.CannedTitleTaken,
			_ => null,
		};

		public static CannedMessageDto ToDto(CannedMessage m) => new() { Id = m.Id, Title = m.Title, Message = m.Message, CreationDate = m.CreationDate };
	}
}
