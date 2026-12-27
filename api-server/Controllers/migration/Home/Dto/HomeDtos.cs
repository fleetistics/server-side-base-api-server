namespace api_server.Home
{
	public sealed class HomeLayoutDto
	{
		public List<string> SectionOrder { get; set; } = [];
		public List<string> CollapsedSections { get; set; } = [];
	}

	public sealed class HomeLayoutPutDto
	{
		public List<string>? SectionOrder { get; set; }
		public List<string>? CollapsedSections { get; set; }
	}

	/// <summary>The jobs not closed and not cancelled. A job can be in several groups; <see cref="Attention"/> counts it once.</summary>
	public sealed class HomeJobCountsDto
	{
		public int Late { get; set; }
		public int RequiresInvoicing { get; set; }
		public int Unscheduled { get; set; }
		public int ActionRequired { get; set; }
		public int Attention { get; set; }
		public int Open { get; set; }
		/// <summary>Every job of the company, closed and cancelled ones included.</summary>
		public int All { get; set; }
	}

	public sealed class HomeJobDto
	{
		public int Id { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		public string Customer { get; set; } = default!;
		public string? AssigneeName { get; set; }
		public decimal Total { get; set; }
		public short StepId { get; set; }
		public DateOnly? PlannedDate { get; set; }
		/// <summary>In one of the four groups.</summary>
		public bool NeedsAttention { get; set; }
	}

	public sealed class HomeAppointmentCountsDto
	{
		/// <summary>Today's jobs with a planned time, cancelled ones left out.</summary>
		public int Timed { get; set; }
		/// <summary>Every job of the company.</summary>
		public int All { get; set; }
	}

	/// <summary>Of the activities the caller may see: the scheduled ones past their time, later today and after today.</summary>
	public sealed class HomeActivityCountsDto
	{
		public int Overdue { get; set; }
		public int Today { get; set; }
		public int Later { get; set; }
		/// <summary>Every visible activity, of any status.</summary>
		public int All { get; set; }
	}

	public sealed class HomeActivityDto
	{
		public int Id { get; set; }
		public short TypeId { get; set; }
		public string Subject { get; set; } = default!;
		public string? CompanyName { get; set; }
		public string? ContactName { get; set; }
		public string? AssignedToName { get; set; }
		public DateTime StartAt { get; set; }
		public bool IsOverdue { get; set; }
	}

	public sealed class HomeStepDto
	{
		/// <summary>assessment (a request), invoice or hold (a job).</summary>
		public string Kind { get; set; } = default!;
		public int RecordId { get; set; }
		public int Number { get; set; }
		public string Title { get; set; } = default!;
		public string Customer { get; set; } = default!;
		/// <summary>Company days on hold; only for hold.</summary>
		public int? Days { get; set; }
		/// <summary>The state the person sees; sent back to dismiss the step.</summary>
		public int Version { get; set; }
		public int InvoiceCount { get; set; }
	}

	public sealed class HomeStepCountsDto
	{
		public int Total { get; set; }
		/// <summary>Steps that would show and are dismissed.</summary>
		public int Dismissed { get; set; }
	}

	public sealed class HomeStepPageDto
	{
		public required List<HomeStepDto> Items { get; set; }
		public int Total { get; set; }
		public int Dismissed { get; set; }
		public int Page { get; set; }
		public int PageSize { get; set; }
	}

	public sealed class HomeStepStateDto
	{
		public int Version { get; set; }
		public int InvoiceCount { get; set; }
	}
}
