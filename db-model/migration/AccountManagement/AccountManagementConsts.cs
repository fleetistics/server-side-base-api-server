namespace db_model.AccountManagement
{
	/// <summary>Constants of the account book.</summary>
	public static class AccountManagementConsts
	{
		/// <summary>The operator (Fleetistics) that owns the rows made by the seed migration. Used by the seed only; endpoints check the company level, not this id.</summary>
		public const int SiteOwnerCompanyId = 10;
	}
}
