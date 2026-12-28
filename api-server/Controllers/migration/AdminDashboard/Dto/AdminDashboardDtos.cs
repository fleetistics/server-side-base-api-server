namespace api_server.AdminDashboard
{
	/// <summary>The users, invitations and access requests of the company, as /admin/user-management counts them.</summary>
	public sealed class AdminUsersDto
	{
		public int Users { get; set; }
		public int Active { get; set; }
		/// <summary>With <see cref="InvitationsExpired"/> the page's list "Open".</summary>
		public int InvitationsPending { get; set; }
		public int InvitationsExpired { get; set; }
		/// <summary>A pending invitation was created more than 7 days ago.</summary>
		public bool HasOldInvitations { get; set; }
		public int AccessRequests { get; set; }
	}

	/// <summary>The company as a buyer. Without a seller every figure is empty.</summary>
	public sealed class AdminBillingDto
	{
		public bool HasSeller { get; set; }
		public decimal OpenBalance { get; set; }
		public int PastDueCount { get; set; }
		public decimal PastDueAmount { get; set; }
		public List<AdminSellerPlansDto> Sellers { get; set; } = [];
		public bool NoBillingContact { get; set; }
		/// <summary>The last 12 billed months that have invoices, oldest first.</summary>
		public List<AdminMonthDto> Months { get; set; } = [];
	}

	public sealed class AdminSellerPlansDto
	{
		public int CompanyId { get; set; }
		public string Name { get; set; } = default!;
		public decimal MonthlyTotal { get; set; }
		public int ActiveCount { get; set; }
	}

	public sealed class AdminMonthDto
	{
		public DateOnly Month { get; set; }
		public decimal Total { get; set; }
	}

	/// <summary>The active units per level and the admin assignments, as /org-structure/organization counts them.</summary>
	public sealed class AdminOrganizationDto
	{
		public int Corporate { get; set; }
		public int Divisions { get; set; }
		public int Regions { get; set; }
		public int Branches { get; set; }
		public int Admins { get; set; }
	}
}
