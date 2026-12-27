namespace db_model.BillingManagement
{
	/// <summary>A PDF sent to one person for signature. The file and what was sent never change; only the state moves, under a lock of this row.</summary>
	public class BillingSignatureDocument
	{
		public int Id { get; set; }
		/// <summary>The sender's company.</summary>
		public int CompanyId { get; set; }
		/// <summary>Counted per sender company, shown as DOC-n.</summary>
		public int Number { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>1 Contract, 2 Addendum, 3 DQF, 4 Finance, 5 Legal, 6 Operations.</summary>
		public short TypeId { get; set; }
		public string? Note { get; set; }
		public int SignerUserId { get; set; }
		/// <summary>The company the signer works in when they open and sign it.</summary>
		public int SignerCompanyId { get; set; }
		public string SignerName { get; set; } = default!;
		/// <summary>The role in the sender's company; null for a person of another company.</summary>
		public string? SignerRole { get; set; }
		/// <summary>The name of the stored file, made by the server.</summary>
		public string FileName { get; set; } = default!;
		public long SizeBytes { get; set; }
		/// <summary>Over the bytes of the file.</summary>
		public string Sha256 { get; set; } = default!;
		/// <summary><see cref="SignatureStatus"/>.</summary>
		public short StatusId { get; set; }
		public int SentByUserId { get; set; }
		public DateTime SentAt { get; set; }
		public DateTime? OpenedAt { get; set; }
		public DateTime? ClosedAt { get; set; }
		public int? ClosedByUserId { get; set; }
		/// <summary>Why the signer declined.</summary>
		public string? CloseReason { get; set; }
		public DateTime? LastReminderAt { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The signature of one document. <see cref="Content"/> is what was signed and by whom, as stored text; <see cref="Sha256"/> is over that text.</summary>
	public class BillingDocumentSignature
	{
		public int Id { get; set; }
		public int DocumentId { get; set; }
		public int UserId { get; set; }
		/// <summary>The name as typed.</summary>
		public string SignerName { get; set; } = default!;
		public DateTime SignedAt { get; set; }
		public string? IpAddress { get; set; }
		public string Content { get; set; } = default!;
		public string Sha256 { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}

	public static class SignatureStatus
	{
		public const short Awaiting = 1;
		public const short Viewed = 2;
		public const short Signed = 3;
		public const short Declined = 4;
		public const short Withdrawn = 5;
	}

	public static class SignatureLimits
	{
		public const int Name = 200;
		public const int Note = 1000;
		public const int SignerName = 200;
		public const int SignerRole = 200;
		public const int FileName = 100;
		public const int Reason = 500;
		public const int MaxPdfBytes = 10 * 1024 * 1024;
		public const short FirstType = 1;
		public const short LastType = 6;
	}
}
