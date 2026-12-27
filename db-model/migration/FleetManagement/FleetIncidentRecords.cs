namespace db_model.FleetManagement
{
	/// <summary>The last incident number of a company in a year.</summary>
	public class FleetIncidentCounter
	{
		public int CompanyId { get; set; }
		public int Year { get; set; }
		public int LastNumber { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>The creation of an incident and every change of its status or severity.</summary>
	public class FleetIncidentChange
	{
		public int Id { get; set; }
		public int IncidentId { get; set; }
		/// <summary><see cref="IncidentChangeKind"/>.</summary>
		public short KindId { get; set; }
		public short? FromId { get; set; }
		public short? ToId { get; set; }
		public int ChangedByUserId { get; set; }
		public DateTime ChangedDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A photo, video or PDF of an incident. The file itself is in the private incident folder.</summary>
	public class FleetIncidentFile
	{
		public int Id { get; set; }
		public int IncidentId { get; set; }
		/// <summary><see cref="IncidentFileKind"/>.</summary>
		public short KindId { get; set; }
		/// <summary>Made by the server.</summary>
		public string FileName { get; set; } = default!;
		public string OriginalName { get; set; } = default!;
		public string ContentType { get; set; } = default!;
		public long SizeBytes { get; set; }
		public int UploadedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>A company's contact for one department.</summary>
	public class FleetIncidentDepartment
	{
		public int CompanyId { get; set; }
		/// <summary><see cref="IncidentDepartment"/>.</summary>
		public short DepartmentId { get; set; }
		public string? ContactName { get; set; }
		public string? Email { get; set; }
		public DateTime LatestUpdate { get; set; }
	}

	/// <summary>One email about an incident to one department. The contact is kept as it was then.</summary>
	public class FleetIncidentShare
	{
		public int Id { get; set; }
		public int IncidentId { get; set; }
		public short DepartmentId { get; set; }
		public string? ContactName { get; set; }
		public string Email { get; set; } = default!;
		public string? Note { get; set; }
		public int SharedByUserId { get; set; }
		public DateTime SharedDate { get; set; }
		/// <summary><see cref="IncidentShareStatus"/>.</summary>
		public short StatusId { get; set; }
		/// <summary>A plain reason, never the mail server's text.</summary>
		public string? Problem { get; set; }
		/// <summary>The Ref of the outbox row.</summary>
		public Guid EmailRef { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
