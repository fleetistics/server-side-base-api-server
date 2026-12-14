namespace api_server.SalesManagement
{
	/// <summary>What a call of the Sales services answered. The controllers map each one to its status and code.</summary>
	public enum SalesOutcome
	{
		Done,
		/// <summary>The caller's company is the public company. 400 <c>NoCompany</c>.</summary>
		NoCompany,
		/// <summary>404 <c>PipelineEntryNotFound</c>.</summary>
		PipelineEntryNotFound,
		/// <summary>404 <c>OpportunityNotFound</c>.</summary>
		OpportunityNotFound,
		/// <summary>404 <c>CompanyNotFound</c>, field CompanyId.</summary>
		CompanyNotFound,
		/// <summary>404 <c>UserNotFound</c>, field OwnerUserId.</summary>
		UserNotFound,
		/// <summary>400 <c>ProductNotFound</c>, field ProductIds.</summary>
		ProductNotFound,
		/// <summary>409 <c>AlreadyInPipeline</c>, field CompanyId.</summary>
		AlreadyInPipeline,
		/// <summary>409 <c>PipelineEntryChanged</c>.</summary>
		PipelineEntryChanged,
		/// <summary>409 <c>OpportunityChanged</c>.</summary>
		OpportunityChanged,
		/// <summary>409 <c>OpportunityNotDeletable</c>.</summary>
		OpportunityNotDeletable,
	}

	public sealed record SalesResult<T>(SalesOutcome Outcome, T? Value = default, string? Message = null)
	{
		public static SalesResult<T> Ok(T value) => new(SalesOutcome.Done, value);
		public static SalesResult<T> Fail(SalesOutcome outcome, string? message = null) => new(outcome, default, message);
	}
}
