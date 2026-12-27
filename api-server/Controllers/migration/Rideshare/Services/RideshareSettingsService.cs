using api_server.FleetManagement;
using api_server.Inventory;
using db_model.Rideshare;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	public sealed record RideshareSettingsResult(RideshareSettingsDto? Settings = null, Dictionary<string, string[]>? Errors = null, bool Changed = false);

	/// <summary>The reminder schedule and the two key texts of a company. A changed schedule applies to reservations made or changed afterwards.</summary>
	public interface IRideshareSettingsService
	{
		Task<RideshareSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken);
		Task<RideshareSettingsResult> SaveReminderAsync(int companyId, short id, RideshareReminderDto request, CancellationToken cancellationToken);
		/// <summary><paramref name="portalUrl"/> is the portal's address as the request shows it, or null.</summary>
		Task<RideshareSettingsResult> SaveKeysAsync(int companyId, RideshareKeysSaveDto request, string? portalUrl, CancellationToken cancellationToken);
	}

	public sealed class RideshareSettingsService(IRepository repository) : IRideshareSettingsService
	{
		private IQueryable<RideshareSettings> Settings(int companyId) => repository.GetQueryable<RideshareSettings>(s => s.CompanyId == companyId);

		public async Task<RideshareSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await Settings(companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			return new RideshareSettingsDto
			{
				Reminders = await RideshareNotices.ScheduleAsync(repository, companyId, cancellationToken),
				KeyPickupText = row?.KeyPickupText, KeyDropoffText = row?.KeyDropoffText,
				Version = row == null ? null : WorkOrderRules.Version(row.LatestUpdate),
			};
		}

		public async Task<RideshareSettingsResult> SaveReminderAsync(int companyId, short id, RideshareReminderDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			if (id is < RideshareReminder.Made or > RideshareReminder.Fuel) errors["Id"] = ["There is no such reminder."];
			var made = id == RideshareReminder.Made;
			if (!made && request.Amount is < 0 or > RideshareLimits.MaxAmount) errors["Amount"] = [$"From 0 to {RideshareLimits.MaxAmount}."];
			if (!made && request.UnitId is not (RideshareUnit.Hours or RideshareUnit.Days)) errors["UnitId"] = ["Choose hours or days."];
			if (errors.Count > 0) return new(Errors: errors);

			await StockTransactions.RunAsync(repository, async () =>
			{
				await RideshareCommon.CompanyLockAsync(repository, companyId, cancellationToken);
				var row = await repository.GetQueryable<RideshareReminderSetting>(s => s.CompanyId == companyId && s.ReminderId == id).AsTracking()
					.SingleOrDefaultAsync(cancellationToken);
				if (row == null) repository.Create(row = new RideshareReminderSetting { CompanyId = companyId, ReminderId = id });
				(row.IsOn, row.Amount, row.UnitId) = (request.IsOn, made ? (short)0 : request.Amount, made ? RideshareUnit.Hours : request.UnitId);
				await repository.SaveAsync(cancellationToken);
				return (true, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return new(await GetAsync(companyId, cancellationToken));
		}

		public async Task<RideshareSettingsResult> SaveKeysAsync(int companyId, RideshareKeysSaveDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var pickup = string.IsNullOrWhiteSpace(request.KeyPickupText) ? null : request.KeyPickupText.Trim();
			var dropoff = string.IsNullOrWhiteSpace(request.KeyDropoffText) ? null : request.KeyDropoffText.Trim();
			var errors = new Dictionary<string, string[]>();
			if (pickup?.Length > RideshareLimits.KeyText) errors["KeyPickupText"] = [$"At most {RideshareLimits.KeyText} characters."];
			if (dropoff?.Length > RideshareLimits.KeyText) errors["KeyDropoffText"] = [$"At most {RideshareLimits.KeyText} characters."];
			if (errors.Count > 0) return new(Errors: errors);

			var changed = await StockTransactions.RunAsync(repository, async () =>
			{
				await RideshareCommon.CompanyLockAsync(repository, companyId, cancellationToken);
				var row = await Settings(companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if ((row == null ? null : WorkOrderRules.Version(row.LatestUpdate)) != (string.IsNullOrWhiteSpace(request.Version) ? null : request.Version.Trim())) return (true, false);
				if (row == null) repository.Create(row = new RideshareSettings { CompanyId = companyId });
				(row.KeyPickupText, row.KeyDropoffText, row.PortalUrl) = (pickup, dropoff, portalUrl ?? row.PortalUrl);
				await repository.SaveAsync(cancellationToken);
				return (false, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return changed ? new(Changed: true) : new(await GetAsync(companyId, cancellationToken));
		}
	}
}
