using db_model.Companies;

namespace db_model.TimeOff
{
	/// <summary>A request for time off. Never deleted.</summary>
	public class TimeOffRequest
	{
		public int Id { get; set; }
		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>Per company, from 1001; shown as TO-1001.</summary>
		public int Number { get; set; }
		/// <summary>The person who is away.</summary>
		public int UserId { get; set; }
		/// <summary><see cref="TimeOffType"/>.</summary>
		public short TypeId { get; set; }
		/// <summary>Only for the type Other.</summary>
		public string? OtherType { get; set; }
		public DateOnly StartDate { get; set; }
		/// <summary>The last day away, included.</summary>
		public DateOnly EndDate { get; set; }
		public string? Reason { get; set; }
		/// <summary><see cref="TimeOffStatus"/>.</summary>
		public short StatusId { get; set; }
		/// <summary>Who approved or denied; kept when the request is cancelled afterwards.</summary>
		public int? DecidedByUserId { get; set; }
		public DateTime? DecidedDate { get; set; }
		public string? Note { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
	}

	/// <summary>The last request number of a company. Raised by one upsert inside the request's transaction, which keeps the row locked.</summary>
	public class TimeOffRequestCounter
	{
		public int CompanyId { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One change of the status of a request.</summary>
	public class TimeOffRequestChange
	{
		public int Id { get; set; }
		public int RequestId { get; set; }
		/// <summary>Null when the request was submitted.</summary>
		public short? FromStatusId { get; set; }
		public short ToStatusId { get; set; }
		public string? Note { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
