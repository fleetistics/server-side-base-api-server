using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.AccountManagement;
using db_model.AuditLogs;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.AccountManagement
{
	public enum PaymentOutcome
	{
		Done,
		Invalid,
		NotSiteOwner,
		AccountNotFound,
		AccountChanged,
		/// <summary>The number of accounts differs from the one the window showed; the answer holds the new one.</summary>
		FeeStartCountChanged,
		/// <summary>Only a suspended account can be reactivated.</summary>
		AccountStatus,
	}

	public sealed record PaymentResult<T>(PaymentOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null)
	{
		public static implicit operator PaymentResult<T>(PaymentOutcome outcome) => new(outcome);
	}

	public sealed record PaymentCaller(int UserId, int CompanyId, int SessionId);

	public interface IAccountPaymentsService
	{
		Task<PaymentResult<PaymentSettingsDto>> GetAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken);
		Task<PaymentResult<PaymentSettingsDto>> SaveAsync(PaymentCaller caller, int companyId, PaymentSettingsPutDto request, CancellationToken cancellationToken);
		Task<PaymentResult<FeeStartPreviewDto>> FeeStartPreviewAsync(int callerCompanyId, CancellationToken cancellationToken);
		/// <summary>Sets the start month of every account of the book that has the fee on and none yet.</summary>
		Task<PaymentResult<FeeStartPreviewDto>> StartFeeAsync(PaymentCaller caller, FeeStartDto request, CancellationToken cancellationToken);
		Task<PaymentResult<PaymentSettingsDto>> ReactivateAsync(PaymentCaller caller, int companyId, CancellationToken cancellationToken);
		/// <summary>The caller's own company as an account of the operator.</summary>
		Task<MyPaymentSettingsDto> MineAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class AccountPaymentsService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IAccountPaymentsService
	{
		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		private async Task<DateOnly> CurrentMonthAsync(int companyId, CancellationToken cancellationToken) =>
			DocumentRules.FirstOfMonth(CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _));

		private DateTime Now => time.GetUtcNow().UtcDateTime;

		public async Task<PaymentResult<PaymentSettingsDto>> GetAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return PaymentOutcome.NotSiteOwner;
			var row = await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == callerCompanyId && a.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return PaymentOutcome.AccountNotFound;
			var name = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken) ?? "";
			var log = await repository.GetQueryable<CompanyAccountPaymentLog>(l => l.OwnerCompanyId == callerCompanyId && l.CompanyId == companyId).AsNoTracking()
				.OrderByDescending(l => l.Id).ToListAsync(cancellationToken);
			var names = await PersonNames.ReadAsync(repository, log.Select(l => l.UserId).Distinct().ToList(), cancellationToken);
			var current = await CurrentMonthAsync(callerCompanyId, cancellationToken);
			return new(PaymentOutcome.Done, new PaymentSettingsDto
			{
				CompanyId = companyId, Name = name, PurchaseOrdersAllowed = row.PurchaseOrdersAllowed, FeeEnabled = row.FeeEnabled, FeeRate = row.FeeRate, FeeStartMonth = row.FeeStartMonth,
				CurrentMonth = current, CanChangeStart = row.FeeStartMonth == null || row.FeeStartMonth > current, Version = DocumentRules.VersionOf(row.LatestUpdate),
				Log = log.Select(l => new PaymentLogDto
				{
					KindId = l.KindId, OldValue = l.OldValue, NewValue = l.NewValue, Reason = l.Reason, By = names.GetValueOrDefault(l.UserId),
					Date = new DateTimeOffset(DateTime.SpecifyKind(l.CreationDate, DateTimeKind.Utc)).ToUnixTimeSeconds(),
				}).ToList(),
			});
		}

		public async Task<PaymentResult<PaymentSettingsDto>> SaveAsync(PaymentCaller caller, int companyId, PaymentSettingsPutDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return PaymentOutcome.NotSiteOwner;
			var errors = new Dictionary<string, string[]>();
			if (request.FeeRate < 0 || request.FeeRate >= 100 || decimal.Round(request.FeeRate, 2) != request.FeeRate) errors["FeeRate"] = ["From 0 to below 100, with at most 2 decimals."];
			if (request.FeeStartMonth is { Day: not 1 }) errors["FeeStartMonth"] = ["Choose a month."];
			if (request.Version == null) errors["Version"] = ["Load the settings again."];
			if (errors.Count > 0) return new(PaymentOutcome.Invalid, Errors: errors);
			var current = await CurrentMonthAsync(caller.CompanyId, cancellationToken);
			var ownerId = caller.CompanyId;

			PaymentResult<PaymentSettingsDto>? refused;
			try
			{
				refused = await StockTransactions.RunAsync<PaymentResult<PaymentSettingsDto>?>(repository, async () =>
				{
					repository.DbContext.ChangeTracker.Clear();
					var row = await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerId && a.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
					if (row == null) return (PaymentOutcome.AccountNotFound, false);
					if (request.Version != DocumentRules.VersionOf(row.LatestUpdate)) return (PaymentOutcome.AccountChanged, false);
					var now = Now;
					var changes = new List<(string Name, string? Old, string? New)>();
					if (request.FeeStartMonth != row.FeeStartMonth)
					{
						// A month that has begun stays; staff turn the fee off instead.
						var why = row.FeeStartMonth is { } begun && begun <= current ? "The fee has started. Turn it off instead."
							: request.FeeStartMonth is { } wanted && wanted < current ? "Choose the current month or a later one." : null;
						if (why != null) return (new PaymentResult<PaymentSettingsDto>(PaymentOutcome.Invalid, Errors: new() { ["FeeStartMonth"] = [why] }), false);
						changes.Add(("fee start", PaymentSettings.MonthText(row.FeeStartMonth), PaymentSettings.MonthText(request.FeeStartMonth)));
						PaymentSettings.Log(repository, ownerId, companyId, AccountPaymentLogKind.FeeStart, changes[^1].Old, changes[^1].New, caller.UserId, now);
						row.FeeStartMonth = request.FeeStartMonth;
					}
					if (request.FeeEnabled != row.FeeEnabled)
					{
						changes.Add(("fee", PaymentSettings.OnOff(row.FeeEnabled), PaymentSettings.OnOff(request.FeeEnabled)));
						PaymentSettings.Log(repository, ownerId, companyId, AccountPaymentLogKind.Fee, changes[^1].Old, changes[^1].New, caller.UserId, now);
						row.FeeEnabled = request.FeeEnabled;
					}
					if (request.FeeRate != row.FeeRate)
					{
						changes.Add(("fee rate", PaymentSettings.Money(row.FeeRate), PaymentSettings.Money(request.FeeRate)));
						PaymentSettings.Log(repository, ownerId, companyId, AccountPaymentLogKind.FeeRate, changes[^1].Old, changes[^1].New, caller.UserId, now);
						row.FeeRate = request.FeeRate;
					}
					var before = row.PurchaseOrdersAllowed;
					if (await PaymentSettings.SetPurchaseOrdersAsync(repository, row, request.PurchaseOrdersAllowed, caller.UserId, now, cancellationToken))
						changes.Add(("purchase orders", PaymentSettings.OnOff(before), PaymentSettings.OnOff(request.PurchaseOrdersAllowed)));
					// An unchanged value writes nothing.
					if (changes.Count == 0) return (null, false);
					var name = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.AccountPaymentSettingsChanged,
						$"{name}: {string.Join(", ", changes.Select(c => $"{c.Name} {c.Old ?? "not set"} to {c.New ?? "not set"}"))}",
						changes.ToDictionary(c => c.Name, c => $"{c.Old ?? "not set"} to {c.New ?? "not set"}"));
					await repository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { refused = PaymentOutcome.AccountChanged; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return refused ?? await GetAsync(ownerId, companyId, cancellationToken);
		}

		private IQueryable<CompanyAccount> NotStarted(int ownerId) => repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerId && a.FeeStartMonth == null);

		private async Task<FeeStartPreviewDto> PreviewAsync(int ownerId, CancellationToken cancellationToken) => new()
		{
			CurrentMonth = await CurrentMonthAsync(ownerId, cancellationToken),
			Count = await NotStarted(ownerId).CountAsync(a => a.FeeEnabled, cancellationToken),
			LeftOutFeeOff = await NotStarted(ownerId).CountAsync(a => !a.FeeEnabled, cancellationToken),
		};

		public async Task<PaymentResult<FeeStartPreviewDto>> FeeStartPreviewAsync(int callerCompanyId, CancellationToken cancellationToken) =>
			await IsSiteOwnerAsync(callerCompanyId, cancellationToken) ? new PaymentResult<FeeStartPreviewDto>(PaymentOutcome.Done, await PreviewAsync(callerCompanyId, cancellationToken)) : PaymentOutcome.NotSiteOwner;

		public async Task<PaymentResult<FeeStartPreviewDto>> StartFeeAsync(PaymentCaller caller, FeeStartDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return PaymentOutcome.NotSiteOwner;
			var current = await CurrentMonthAsync(caller.CompanyId, cancellationToken);
			if (request.Month.Day != 1 || request.Month < current) return new(PaymentOutcome.Invalid, Errors: new() { ["Month"] = ["Choose the current month or a later one."] });
			var ownerId = caller.CompanyId;
			var outcome = PaymentOutcome.Done;
			try
			{
				outcome = await StockTransactions.RunAsync(repository, async () =>
				{
					repository.DbContext.ChangeTracker.Clear();
					// The rows are locked, so the number that is compared is the number that is started.
					var rows = await repository.DbContext.Set<CompanyAccount>()
						.FromSql($"SELECT * FROM account_company_account WHERE \"OwnerCompanyId\" = {ownerId} AND \"FeeStartMonth\" IS NULL AND \"FeeEnabled\" ORDER BY \"Id\" FOR UPDATE")
						.AsTracking().ToListAsync(cancellationToken);
					if (rows.Count != request.Count) return (PaymentOutcome.FeeStartCountChanged, false);
					if (rows.Count == 0) return (PaymentOutcome.Done, false);
					var now = Now;
					var month = PaymentSettings.MonthText(request.Month);
					foreach (var row in rows)
					{
						PaymentSettings.Log(repository, ownerId, row.CompanyId, AccountPaymentLogKind.FeeStart, null, month, caller.UserId, now);
						row.FeeStartMonth = request.Month;
					}
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.AccessFeeStarted,
						$"Access fee started for {rows.Count} accounts from {month}", new { accounts = rows.Count.ToString(), month });
					await repository.SaveAsync(cancellationToken);
					return (PaymentOutcome.Done, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { outcome = PaymentOutcome.AccountChanged; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return new(outcome, outcome == PaymentOutcome.AccountChanged ? null : await PreviewAsync(ownerId, cancellationToken));
		}

		public async Task<PaymentResult<PaymentSettingsDto>> ReactivateAsync(PaymentCaller caller, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return PaymentOutcome.NotSiteOwner;
			var ownerId = caller.CompanyId;
			PaymentOutcome outcome;
			try
			{
				outcome = await StockTransactions.RunAsync(repository, async () =>
				{
					repository.DbContext.ChangeTracker.Clear();
					if (!await repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerId && a.CompanyId == companyId).AnyAsync(cancellationToken)) return (PaymentOutcome.AccountNotFound, false);
					var company = (await repository.DbContext.Set<Company>().FromSql($"SELECT * FROM company WHERE \"Id\" = {companyId} FOR UPDATE").AsTracking().ToListAsync(cancellationToken)).SingleOrDefault();
					if (company == null) return (PaymentOutcome.AccountNotFound, false);
					if (company.StatusId != CompanyStatus.Suspended) return (PaymentOutcome.AccountStatus, false);
					var now = Now;
					company.StatusId = CompanyStatus.Active;
					PaymentSettings.Log(repository, ownerId, companyId, AccountPaymentLogKind.Reactivated, "Suspended", "Active", caller.UserId, now);
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.AccountReactivated, $"Reactivated the account {company.Name}", new { account = company.Name });
					await repository.SaveAsync(cancellationToken);
					return (PaymentOutcome.Done, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { outcome = PaymentOutcome.AccountChanged; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return outcome == PaymentOutcome.Done ? await GetAsync(ownerId, companyId, cancellationToken) : outcome;
		}

		public async Task<MyPaymentSettingsDto> MineAsync(int companyId, CancellationToken cancellationToken)
		{
			var owners = repository.GetQueryable<Company>(c => c.PermissionLevelId == CompanyPermissionLevel.SiteOwner);
			var row = await repository.GetQueryable<CompanyAccount>(a => a.CompanyId == companyId && owners.Any(o => o.Id == a.OwnerCompanyId)).AsNoTracking()
				.OrderBy(a => a.Id).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return new MyPaymentSettingsDto { IsAccount = false, PurchaseOrdersAllowed = false, FeeEnabled = false, FeeRate = 0m };
			var seller = await repository.GetQueryable<Company>(c => c.Id == row.OwnerCompanyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			return new MyPaymentSettingsDto
			{
				IsAccount = true, SellerName = seller, PurchaseOrdersAllowed = row.PurchaseOrdersAllowed, FeeEnabled = row.FeeEnabled, FeeRate = row.FeeRate, FeeStartMonth = row.FeeStartMonth,
			};
		}
	}
}
