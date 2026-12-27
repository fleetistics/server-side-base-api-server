namespace api_server.BillingManagement
{
	/// <summary>A person who can be asked to sign, in the company they would sign in.</summary>
	public class SignatureSignerDto
	{
		public int UserId { get; set; }
		public int CompanyId { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>The role in the caller's company, or the name of the person's company.</summary>
		public string Detail { get; set; } = default!;
		public bool IsOwnCompany { get; set; }
	}

	public class SignatureSendRequest
	{
		public string? Name { get; set; }
		/// <summary>1..6.</summary>
		public short TypeId { get; set; }
		public string? Note { get; set; }
		public int SignerUserId { get; set; }
		public int SignerCompanyId { get; set; }
		public IFormFile? File { get; set; }
	}

	public class SignatureSentDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		/// <summary>An email to the signer is on its way.</summary>
		public bool EmailSent { get; set; }
	}

	public class SignatureQuery
	{
		/// <summary>all (default), pending, signed or declined.</summary>
		public string? Status { get; set; }
		public int Page { get; set; } = 1;
	}

	public class SignatureRowDto
	{
		/// <summary>document or quote (a signed sales quote).</summary>
		public string Kind { get; set; } = default!;
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string Name { get; set; } = default!;
		/// <summary>Null for a quote.</summary>
		public short? TypeId { get; set; }
		public string SignerName { get; set; } = default!;
		public string SignerDetail { get; set; } = default!;
		public DateTime SentAt { get; set; }
		public DateTime? SignedAt { get; set; }
		/// <summary>1 Awaiting, 2 Viewed, 3 Signed, 4 Declined, 5 Withdrawn.</summary>
		public short StatusId { get; set; }
		public bool CanSign { get; set; }
		public bool CanRemind { get; set; }
		public bool CanWithdraw { get; set; }
		public bool CanOpenFile { get; set; }
		public bool CanOpenRecord { get; set; }
		/// <summary>For a quote: seller or buyer, the side the caller's company is on.</summary>
		public string? QuoteSide { get; set; }
	}

	public class SignatureListDto
	{
		public List<SignatureRowDto> Items { get; set; } = [];
		/// <summary>Rows the filter matches.</summary>
		public int TotalMatching { get; set; }
		public int PageSize { get; set; }
		public int Total { get; set; }
		public int Pending { get; set; }
		public int Signed { get; set; }
		public int Declined { get; set; }
	}

	public class SignatureDetailDto
	{
		public int Id { get; set; }
		public string Number { get; set; } = default!;
		public string Name { get; set; } = default!;
		public short TypeId { get; set; }
		public string? Note { get; set; }
		public short StatusId { get; set; }
		public string SenderCompany { get; set; } = default!;
		public string SenderName { get; set; } = default!;
		public string SignerName { get; set; } = default!;
		public string SignerDetail { get; set; } = default!;
		public long SizeBytes { get; set; }
		public DateTime SentAt { get; set; }
		public DateTime? OpenedAt { get; set; }
		public DateTime? ClosedAt { get; set; }
		public string? DeclineReason { get; set; }
		public DateTime? LastReminderAt { get; set; }
		/// <summary>Set while the next reminder is not yet possible.</summary>
		public DateTime? NextReminderAt { get; set; }
		public bool IsSigner { get; set; }
		public bool CanSign { get; set; }
		public bool CanRemind { get; set; }
		public bool CanWithdraw { get; set; }
		public bool CanOpenFile { get; set; }
		public bool CanOpenRecord { get; set; }
		/// <summary>For the signer of an open document: the text they agree to.</summary>
		public string? ConsentText { get; set; }
	}

	public class SignatureSignDto
	{
		public bool Agreed { get; set; }
		/// <summary>The signer's name as typed.</summary>
		public string? Name { get; set; }
		/// <summary>The consent text the signer was shown.</summary>
		public string? ConsentText { get; set; }
	}

	public class SignatureDeclineDto
	{
		public string? Reason { get; set; }
	}

	/// <summary>The record of a signed document, from the stored content only.</summary>
	public class SignatureRecordDto
	{
		public string Number { get; set; } = default!;
		public string Name { get; set; } = default!;
		public string Type { get; set; } = default!;
		public string? Note { get; set; }
		public string SenderCompany { get; set; } = default!;
		public string SenderName { get; set; } = default!;
		public string SignerCompany { get; set; } = default!;
		public DateTime SentAt { get; set; }
		public DateTime OpenedAt { get; set; }
		public string FileSha256 { get; set; } = default!;
		public long SizeBytes { get; set; }
		public string ConsentText { get; set; } = default!;
		public string SignerName { get; set; } = default!;
		public string UserName { get; set; } = default!;
		public DateTime SignedAt { get; set; }
		public string? IpAddress { get; set; }
		public string RecordSha256 { get; set; } = default!;
	}
}
