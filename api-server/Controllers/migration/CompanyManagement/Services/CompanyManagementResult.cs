namespace api_server.CompanyManagement
{
	/// <summary>What a write of the company-management lists (canned messages, KPI standards, links) answered. The controller maps each one to its status and code.</summary>
	public enum CompanyManagementOutcome
	{
		Done,
		/// <summary>The caller's company is the public company (a user with no company). 400 <c>NoCompany</c>.</summary>
		NoCompany,
		/// <summary>404 <c>CannedMessageNotFound</c>.</summary>
		CannedMessageNotFound,
		/// <summary>404 <c>KpiStandardNotFound</c>.</summary>
		KpiStandardNotFound,
		/// <summary>404 <c>LinkNotFound</c>.</summary>
		LinkNotFound,
		/// <summary>A rule that needs the catalog or the row failed. 400 <c>ValidationFailed</c>, field in <see cref="CompanyManagementResult{T}.Field"/>.</summary>
		Invalid,
		/// <summary>The company already has a canned message with that title (case-insensitive). 409 <c>CannedTitleTaken</c>, field Title.</summary>
		CannedTitleTaken,
		/// <summary>The company already has that KPI. 409 <c>KpiAlreadyAdded</c>, field KpiKey.</summary>
		KpiAlreadyAdded,
		/// <summary>The row changed between the load and the save. 409 <c>CannedMessageChanged</c>.</summary>
		CannedMessageChanged,
		/// <summary>409 <c>KpiStandardChanged</c>.</summary>
		KpiStandardChanged,
		/// <summary>409 <c>LinkChanged</c>.</summary>
		LinkChanged,
	}

	public sealed record CompanyManagementResult<T>(CompanyManagementOutcome Outcome, T? Value = default, string? Message = null, string? Field = null)
	{
		public static CompanyManagementResult<T> Ok(T value) => new(CompanyManagementOutcome.Done, value);
		public static CompanyManagementResult<T> Fail(CompanyManagementOutcome outcome, string? message = null, string? field = null) => new(outcome, default, message, field);
		public static CompanyManagementResult<T> Invalid(string field, string message) => new(CompanyManagementOutcome.Invalid, default, message, field);
	}
}
