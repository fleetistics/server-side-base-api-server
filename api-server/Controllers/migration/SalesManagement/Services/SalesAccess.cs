using db_model.Companies;

namespace api_server.SalesManagement
{
	/// <summary>
	/// The one place that says for which company Sales is closed (the owner's decision: the public company). Its lists are empty, its figures and reports are zero, one quote is not found and every
	/// write answers 400 <c>NoCompany</c>. The pipeline, opportunity and lookup services keep their own checks.
	/// </summary>
	public static class SalesAccess
	{
		public static bool IsClosed(int companyId) => companyId == CompanyConsts.PublicCompanyId;
	}
}
