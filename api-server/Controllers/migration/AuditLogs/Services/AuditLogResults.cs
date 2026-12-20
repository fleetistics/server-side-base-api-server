namespace api_server.AuditLogs
{
	/// <summary>Why an audit log call did not finish. The name is the error <c>code</c> sent to the client.</summary>
	public enum AuditLogOutcome
	{
		Done,
		/// <summary>DateFrom is after DateTo.</summary>
		InvalidDateRange,
		/// <summary>Page or PageSize is out of range. <c>Errors</c> names the fields.</summary>
		ValidationFailed,
	}

	public sealed record AuditLogResult<T>(AuditLogOutcome Outcome, T? Value = default, IDictionary<string, string[]>? Errors = null)
	{
		public static AuditLogResult<T> Ok(T value) => new(AuditLogOutcome.Done, value);
		public static AuditLogResult<T> Fail(AuditLogOutcome outcome, IDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
	}

	/// <summary>The CSV file of an export.</summary>
	public sealed record AuditLogFile(byte[] Content, string FileName, int RowCount);
}
