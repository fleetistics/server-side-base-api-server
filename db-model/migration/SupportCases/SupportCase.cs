using db_model.Companies;

namespace db_model.SupportCases
{
	/// <summary>A support case of a company with Fleetistics. Never deleted. The staff side (AID-98) uses the same tables.</summary>
	public class SupportCase
	{
		public int Id { get; set; }
		/// <summary>One series for all companies, shown as CASE-1001. The public key.</summary>
		public int Number { get; set; }
		/// <summary>The owning company. Every customer query filters by it.</summary>
		public int CompanyId { get; set; }
		public int CreatedByUserId { get; set; }
		public int? AssignedToUserId { get; set; }
		public required string ContactName { get; set; }
		public required string Email { get; set; }
		public string? CcEmail { get; set; }
		public required string Phone { get; set; }
		/// <summary><see cref="SupportCaseBestTime"/>.</summary>
		public short BestTimeId { get; set; }
		/// <summary>IANA name.</summary>
		public required string TimeZone { get; set; }
		public string? Remark { get; set; }
		public required string Title { get; set; }
		public string? Description { get; set; }
		public short CategoryId { get; set; }
		public short PriorityId { get; set; }
		public short StatusId { get; set; }
		/// <summary>Made by the client for one new case; unique in the company.</summary>
		public Guid RequestKey { get; set; }
		public DateTime CreationDate { get; set; }
		/// <summary>
		/// What the customer sees as "Last Update". It moves on customer-visible events only (message, file, status, assignment, priority).
		/// Internal notes and internal fields must not move it.
		/// </summary>
		public DateTime LastActivityDate { get; set; }
		/// <summary>The row's lock token. Never sent to the customer: internal changes may move it.</summary>
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
	}

	public class SupportCaseMessage
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		public required string Body { get; set; }
		public bool IsFromSupport { get; set; }
		public int CreatedByUserId { get; set; }
		/// <summary>Unique in the case.</summary>
		public Guid RequestKey { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	public class SupportCaseFile
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		public short KindId { get; set; }
		public required string FileName { get; set; }
		public required string OriginalName { get; set; }
		public required string ContentType { get; set; }
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The history of a case that the customer sees.</summary>
	public class SupportCaseChange
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		/// <summary><see cref="SupportCaseChangeKind"/>.</summary>
		public short KindId { get; set; }
		/// <summary>Status or priority codes, by the kind.</summary>
		public short? FromId { get; set; }
		public short? ToId { get; set; }
		public int? FromUserId { get; set; }
		public int? ToUserId { get; set; }
		public string? Reason { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Staff only, at most one per case. No customer service reads it.</summary>
	public class SupportCaseInternal
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		public string? ManufacturerCase { get; set; }
		public string? ShippingTicket { get; set; }
		public string? Installer { get; set; }
		public string? Memo { get; set; }
		public short? ColorTagId { get; set; }
		public short? NextStepId { get; set; }
		public short? DepartmentId { get; set; }
		public short? TypeId { get; set; }
		public int UpdatedByUserId { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>Staff only. No customer service reads it.</summary>
	public class SupportCaseNote
	{
		public int Id { get; set; }
		public int CaseId { get; set; }
		public required string Body { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
