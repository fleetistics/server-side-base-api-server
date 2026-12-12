using api_server.CompanySettings;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>The one read of the seller's taxRate setting, shared by quotes, orders and Quick Order. Static: no state.</summary>
	public static class BillingTaxReader
	{
		/// <summary>The company row first, then the global row (the spec's read order); null when neither has a value.</summary>
		public static async Task<string?> ReadTextAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<UserSettings>(e => e.UserId == null && e.ClientApplicationId == null && e.ClientDevicePlatformId == null && e.Name == CompanySettingNames.TaxRate
					&& (e.CompanyId == companyId || e.CompanyId == null) && e.Value != null)
				.AsNoTracking().OrderBy(e => e.CompanyId == null).ThenBy(e => e.Id).Select(e => e.Value).FirstOrDefaultAsync(cancellationToken);

		/// <summary>The rate (percent) and whether a valid one is set.</summary>
		public static async Task<(decimal Rate, bool IsSet)> ReadAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			DocumentRules.TaxRateFrom(await ReadTextAsync(repository, companyId, cancellationToken));
	}
}
