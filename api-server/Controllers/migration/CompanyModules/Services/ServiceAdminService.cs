using api_server.AccountManagement;
using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.AccountManagement;
using db_model.AuditLogs;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.CompanyModules;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyModules
{
	public enum ServiceAdminOutcome
	{
		Done,
		Invalid,
		NotSiteOwner,
		ModuleNotFound,
		PackageNotFound,
		AccountNotFound,
		Changed,
		CompaniesChanged,
	}

	public sealed record ServiceCaller(int UserId, int CompanyId, int SessionId);

	public sealed record ServiceAdminResult<T>(ServiceAdminOutcome Outcome, T? Value = default, Dictionary<string, string[]>? Errors = null)
	{
		public static implicit operator ServiceAdminResult<T>(ServiceAdminOutcome outcome) => new(outcome);
	}

	public interface IServiceAdminService
	{
		Task<ServiceAdminResult<ServiceOffersDto>> OffersAsync(int callerCompanyId, CancellationToken cancellationToken);
		Task<ServiceAdminResult<ServicePricingPreviewDto>> PricingPreviewAsync(int callerCompanyId, string key, int productId, CancellationToken cancellationToken);
		Task<ServiceAdminResult<ServiceOffersDto>> SaveOfferAsync(ServiceCaller caller, string key, ServiceOfferSaveDto request, CancellationToken cancellationToken);
		Task<ServiceAdminResult<ServicePackagesDto>> PackagesAsync(int callerCompanyId, CancellationToken cancellationToken);
		/// <summary>A new package when <paramref name="id"/> is null.</summary>
		Task<ServiceAdminResult<ServicePackagesDto>> SavePackageAsync(ServiceCaller caller, int? id, ServicePackageSaveDto request, CancellationToken cancellationToken);
		Task<ServiceAdminResult<List<AccountPlanDto>>> PlansAsync(int callerCompanyId, CancellationToken cancellationToken);
		Task<ServiceAdminResult<AccountServicesDto>> AccountAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken);
		Task<ServiceAdminResult<PackagePreviewDto>> PackagePreviewAsync(int callerCompanyId, int companyId, int? packageId, CancellationToken cancellationToken);
		Task<ServiceAdminResult<AccountServicesDto>> SetPackageAsync(ServiceCaller caller, int companyId, AccountPackageSaveDto request, CancellationToken cancellationToken);
		Task<ServiceAdminResult<AccountServicesDto>> SetNoChargeAsync(ServiceCaller caller, int companyId, string key, AccountNoChargeDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Prices, packages and the services of accounts. Every method first checks that the caller's company is an operator (SiteOwner) and reads only its own
	/// offers, packages and account list. Nothing here creates, changes or stops a charge.
	/// </summary>
	public sealed class ServiceAdminService(IRepository repository, IServiceAccess access, ICompanySettingsService settings, TimeProvider time) : IServiceAdminService
	{
		private DateTime Now => time.GetUtcNow().UtcDateTime;

		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		private Task<bool> IsAccountAsync(int ownerId, int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<CompanyAccount>(a => a.OwnerCompanyId == ownerId && a.CompanyId == companyId).AnyAsync(cancellationToken);

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);

		private async Task<Dictionary<int, ServiceProduct>> CatalogAsync(int ownerId, CancellationToken cancellationToken) =>
			await ServiceProduct.ReadAsync(repository, repository.GetQueryable<Product>(p => p.SellerCompanyId == ownerId), cancellationToken);

		private static List<ServiceProductOptionDto> Options(Dictionary<int, ServiceProduct> products) => products.Values.Where(p => p.IsSellable).OrderBy(p => p.Sku)
			.Select(p => new ServiceProductOptionDto { Id = p.Id, Sku = p.Sku, Name = p.Name, Price = p.ListPrice, Unit = p.Unit }).ToList();

		private void Log(int ownerId, int? companyId, string? key, int? packageId, short kind, string? oldValue, string? newValue, int userId, DateTime now) =>
			repository.Create(new CompanyServiceChange
			{
				OwnerCompanyId = ownerId, CompanyId = companyId, ServiceKey = key, PackageId = packageId, KindId = kind, OldValue = Cut(oldValue), NewValue = Cut(newValue), UserId = userId, CreationDate = now,
			});

		private static string? Cut(string? value) => value?.Length > CompanyServiceLimits.LogValue ? value[..CompanyServiceLimits.LogValue] : value;

		private static Dictionary<string, string[]> One(string field, string message) => new() { [field] = [message] };

		private const string ProductRule = "Choose an active recurring product of your catalog with a price above 0.";

		// ---- Offers ----

		public async Task<ServiceAdminResult<ServiceOffersDto>> OffersAsync(int callerCompanyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			var offers = await repository.GetQueryable<CompanyServiceOffer>(o => o.OwnerCompanyId == callerCompanyId).AsNoTracking().ToListAsync(cancellationToken);
			var products = await CatalogAsync(callerCompanyId, cancellationToken);
			var keys = offers.Select(o => o.ServiceKey).ToList();
			var now = Now;
			// Companies by basis. An order counts while it is not cancelled and its charge is not stopped.
			var held = await repository.GetQueryable<CompanyServiceGrant>(g => keys.Contains(g.ServiceKey) && g.EndedDate == null && g.BasisId != CompanyServiceBasis.Order
					&& (g.BasisId != CompanyServiceBasis.Trial || g.TrialEndsAt > now))
				.GroupBy(g => new { g.ServiceKey, g.BasisId }).Select(g => new { g.Key.ServiceKey, g.Key.BasisId, Count = g.Select(x => x.CompanyId).Distinct().Count() }).ToListAsync(cancellationToken);
			var today = await TodayAsync(callerCompanyId, cancellationToken);
			var ordered = await (from g in repository.GetQueryable<CompanyServiceGrant>(g => keys.Contains(g.ServiceKey) && g.EndedDate == null && g.BasisId == CompanyServiceBasis.Order).AsNoTracking()
								 join l in repository.GetQueryable<BillingDocumentLine>().AsNoTracking() on g.OrderLineId equals (int?)l.Id
								 join d in repository.GetQueryable<BillingDocument>(d => d.StatusId != BillingDocumentStatus.Cancelled).AsNoTracking() on l.DocumentId equals d.Id
								 join c0 in repository.GetQueryable<BillingRecurringCharge>().AsNoTracking() on l.Id equals c0.OrderLineId into charges
								 from c in charges.DefaultIfEmpty()
								 join p0 in repository.GetQueryable<BillingOrderLineProgress>().AsNoTracking() on l.Id equals p0.LineId into progresses
								 from p in progresses.DefaultIfEmpty()
								 where (c != null || p == null || p.ReturnedUnits < l.Quantity) && (c == null || c.StoppedFrom == null || c.StoppedFrom > today)
								 select new { g.ServiceKey, g.CompanyId }).Distinct().ToListAsync(cancellationToken);
			return new(ServiceAdminOutcome.Done, new ServiceOffersDto
			{
				Products = Options(products),
				Services = ModuleList.All.Select(m =>
				{
					var offer = offers.FirstOrDefault(o => o.ServiceKey == m.Key);
					var product = offer == null ? null : products.GetValueOrDefault(offer.ProductId);
					int Of(short basis) => held.FirstOrDefault(h => h.ServiceKey == m.Key && h.BasisId == basis)?.Count ?? 0;
					return new ServiceOfferDto
					{
						Key = m.Key, Name = ModuleList.NameOf(m.Key), ProductId = offer?.ProductId, ProductName = product?.Name, Price = product?.Price, Unit = product?.Unit,
						IsOffered = offer?.IsOffered ?? false, TrialDays = offer?.TrialDays ?? CompanyServiceLimits.TrialDaysDefault,
						Version = offer == null ? 0 : DocumentRules.VersionOf(offer.LatestUpdate), IsPriced = offer?.PricedAt != null,
						NoCharge = Of(CompanyServiceBasis.NoCharge), Package = Of(CompanyServiceBasis.Package), Trial = Of(CompanyServiceBasis.Trial),
						Order = ordered.Count(o => o.ServiceKey == m.Key),
					};
				}).ToList(),
			});
		}

		/// <summary>The companies that get "Included at no charge" at the first price: all whose switch is on or was never touched, running demos left out.</summary>
		private async Task<int> NoChargeCountAsync(string key, DateOnly today, CancellationToken cancellationToken) =>
			await repository.DbContext.Database.SqlQuery<int>($@"SELECT count(*)::int AS ""Value"" FROM company c
				WHERE NOT EXISTS (SELECT 1 FROM demo_account d WHERE d.""CompanyId"" = c.""Id"" AND d.""EndedDate"" IS NULL AND d.""LastDay"" >= {today})
				AND COALESCE((SELECT e.""IsOn"" FROM company_module_event e WHERE e.""CompanyId"" = c.""Id"" AND e.""ModuleKey"" = {key} ORDER BY e.""Id"" DESC LIMIT 1), TRUE)
				AND NOT EXISTS (SELECT 1 FROM company_service s WHERE s.""CompanyId"" = c.""Id"" AND s.""ServiceKey"" = {key} AND s.""BasisId"" = {CompanyServiceBasis.NoCharge} AND s.""EndedDate"" IS NULL)").SingleAsync(cancellationToken);

		private Task<int> GiveNoChargeAsync(string key, DateOnly today, int userId, DateTime now, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO company_service (""CompanyId"", ""ServiceKey"", ""BasisId"", ""CreationDate"", ""CreatedByUserId"")
				SELECT c.""Id"", {key}, {CompanyServiceBasis.NoCharge}, {now}, {userId} FROM company c
				WHERE NOT EXISTS (SELECT 1 FROM demo_account d WHERE d.""CompanyId"" = c.""Id"" AND d.""EndedDate"" IS NULL AND d.""LastDay"" >= {today})
				AND COALESCE((SELECT e.""IsOn"" FROM company_module_event e WHERE e.""CompanyId"" = c.""Id"" AND e.""ModuleKey"" = {key} ORDER BY e.""Id"" DESC LIMIT 1), TRUE)
				AND NOT EXISTS (SELECT 1 FROM company_service s WHERE s.""CompanyId"" = c.""Id"" AND s.""ServiceKey"" = {key} AND s.""BasisId"" = {CompanyServiceBasis.NoCharge} AND s.""EndedDate"" IS NULL)", cancellationToken);

		/// <summary>
		/// The orders this seller already has for the product give the service too: a customer who pays is not told that it is free. No charge and no switch is touched.
		/// </summary>
		private Task<int> LinkExistingOrdersAsync(int ownerId, string key, int productId, DateOnly today, int userId, DateTime now, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO company_service (""CompanyId"", ""ServiceKey"", ""BasisId"", ""OrderLineId"", ""CreationDate"", ""CreatedByUserId"")
				SELECT DISTINCT d.""BuyerCompanyId"", {key}, {CompanyServiceBasis.Order}, l.""Id"", {now}, {userId} FROM bill_document_line l
				JOIN bill_document d ON d.""Id"" = l.""DocumentId""
				LEFT JOIN bill_recurring_charge c ON c.""OrderLineId"" = l.""Id""
				LEFT JOIN bill_order_line_progress p ON p.""LineId"" = l.""Id""
				WHERE d.""SellerCompanyId"" = {ownerId} AND d.""DocumentTypeId"" = {BillingDocumentType.Order} AND d.""StatusId"" <> {BillingDocumentStatus.Cancelled}
				AND l.""ProductId"" = {productId} AND l.""IsRecurring""
				AND (c.""Id"" IS NULL OR c.""StoppedFrom"" IS NULL OR c.""StoppedFrom"" > {today})
				AND (c.""Id"" IS NOT NULL OR p.""Id"" IS NULL OR p.""ReturnedUnits"" < l.""Quantity"")
				AND NOT EXISTS (SELECT 1 FROM company_service s WHERE s.""OrderLineId"" = l.""Id"" AND s.""BasisId"" = {CompanyServiceBasis.Order})", cancellationToken);

		public async Task<ServiceAdminResult<ServicePricingPreviewDto>> PricingPreviewAsync(int callerCompanyId, string key, int productId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			if (ModuleList.Find(key) == null) return ServiceAdminOutcome.ModuleNotFound;
			var product = (await CatalogAsync(callerCompanyId, cancellationToken)).GetValueOrDefault(productId);
			if (product?.IsSellable != true) return new(ServiceAdminOutcome.Invalid, Errors: One("ProductId", ProductRule));
			return new(ServiceAdminOutcome.Done, new ServicePricingPreviewDto
			{
				Companies = await NoChargeCountAsync(key, await TodayAsync(callerCompanyId, cancellationToken), cancellationToken), Price = product.ListPrice, Unit = product.Unit,
			});
		}

		public async Task<ServiceAdminResult<ServiceOffersDto>> SaveOfferAsync(ServiceCaller caller, string key, ServiceOfferSaveDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			if (ModuleList.Find(key) == null) return ServiceAdminOutcome.ModuleNotFound;
			var errors = new Dictionary<string, string[]>();
			if (request.ProductId is not > 0) errors["ProductId"] = [ProductRule];
			if (request.TrialDays is not (>= 0 and <= CompanyServiceLimits.TrialDaysMax)) errors["TrialDays"] = [$"Enter a whole number from 0 to {CompanyServiceLimits.TrialDaysMax}."];
			if (request.IsOffered == null) errors["IsOffered"] = ["Required."];
			if (request.Version == null) errors["Version"] = ["Load the services again."];
			if (errors.Count > 0) return new(ServiceAdminOutcome.Invalid, Errors: errors);
			var productId = request.ProductId!.Value;
			var ownerId = caller.CompanyId;
			var today = await TodayAsync(ownerId, cancellationToken);

			ServiceAdminResult<ServiceOffersDto>? refused;
			try
			{
				refused = await StockTransactions.RunAsync<ServiceAdminResult<ServiceOffersDto>?>(repository, async () =>
				{
					// One lock for all offers: a product belongs to one service, and the first price counts companies nobody else may change meanwhile.
					await ServiceLocks.PricingAsync(repository, cancellationToken);
					var offer = await repository.GetQueryable<CompanyServiceOffer>(o => o.ServiceKey == key).SingleOrDefaultAsync(cancellationToken);
					// The row of another operator is not this one's to change.
					if (offer != null && offer.OwnerCompanyId != ownerId) return (ServiceAdminOutcome.NotSiteOwner, false);
					if (request.Version != (offer == null ? 0 : DocumentRules.VersionOf(offer.LatestUpdate))) return (ServiceAdminOutcome.Changed, false);
					var products = await CatalogAsync(ownerId, cancellationToken);
					if (offer?.ProductId != productId)
					{
						if (products.GetValueOrDefault(productId)?.IsSellable != true) return (new ServiceAdminResult<ServiceOffersDto>(ServiceAdminOutcome.Invalid, Errors: One("ProductId", ProductRule)), false);
						if (await repository.GetQueryable<CompanyServiceOffer>(o => o.ServiceKey != key && o.ProductId == productId).AnyAsync(cancellationToken))
							return (new ServiceAdminResult<ServiceOffersDto>(ServiceAdminOutcome.Invalid, Errors: One("ProductId", "Another service is linked to this product.")), false);
					}
					var now = Now;
					var first = offer?.PricedAt == null;
					if (first)
					{
						var count = await NoChargeCountAsync(key, today, cancellationToken);
						if (request.Companies != count)
							return (new ServiceAdminResult<ServiceOffersDto>(ServiceAdminOutcome.CompaniesChanged, Errors: One("Companies", count.ToString())), false);
					}
					string Describe(int id, bool offered, int days) => $"{products.GetValueOrDefault(id)?.Name ?? id.ToString()}, {(offered ? "offered" : "not offered")}, trial {days} days";
					var before = offer == null ? null : Describe(offer.ProductId, offer.IsOffered, offer.TrialDays);
					if (offer != null && offer.ProductId == productId && offer.IsOffered == request.IsOffered && offer.TrialDays == request.TrialDays) return (null, false);
					var newProduct = offer?.ProductId != productId || first;
					if (offer == null)
					{
						offer = new CompanyServiceOffer { ServiceKey = key, OwnerCompanyId = ownerId };
						repository.Create(offer);
					}
					offer.ProductId = productId;
					offer.IsOffered = request.IsOffered!.Value;
					offer.TrialDays = request.TrialDays!.Value;
					offer.PricedAt ??= now;
					var after = Describe(productId, offer.IsOffered, offer.TrialDays);
					var given = first ? await GiveNoChargeAsync(key, today, caller.UserId, now, cancellationToken) : 0;
					var linked = newProduct ? await LinkExistingOrdersAsync(ownerId, key, productId, today, caller.UserId, now, cancellationToken) : 0;
					var logged = after + (first ? $"; {given} companies included at no charge" : "") + (newProduct ? $"; {linked} existing order lines linked" : "");
					Log(ownerId, null, key, null, CompanyServiceChangeKind.Offer, before, logged, caller.UserId, now);
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.ServicePricingChanged,
						$"{ModuleList.NameOf(key)}: {(first ? "first price" : "pricing changed")}{(linked > 0 ? $", {linked} existing order lines linked" : "")}",
						new { service = ModuleList.NameOf(key), old = before, @new = after, includedAtNoCharge = given, existingOrderLines = linked });
					await repository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { refused = ServiceAdminOutcome.Changed; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return refused ?? await OffersAsync(ownerId, cancellationToken);
		}

		// ---- Packages ----

		public async Task<ServiceAdminResult<ServicePackagesDto>> PackagesAsync(int callerCompanyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			var packages = await repository.GetQueryable<CompanyServicePackage>(p => p.OwnerCompanyId == callerCompanyId).AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
			var products = await CatalogAsync(callerCompanyId, cancellationToken);
			var accounts = await repository.GetQueryable<CompanyAccountPackage>(a => a.OwnerCompanyId == callerCompanyId && a.EndedDate == null).GroupBy(a => a.PackageId)
				.Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			return new(ServiceAdminOutcome.Done, new ServicePackagesDto
			{
				Products = Options(products),
				Packages = packages.Select(p =>
				{
					var product = products.GetValueOrDefault(p.ProductId);
					return new ServicePackageDto
					{
						Id = p.Id, Name = p.Name, Text = p.Text, ProductId = p.ProductId, ProductName = product?.Name, Price = product?.Price, Unit = product?.Unit, MinLicences = p.MinLicences,
						IsActive = p.IsActive, ServiceKeys = p.ServiceKeys, Accounts = accounts.GetValueOrDefault(p.Id), Version = DocumentRules.VersionOf(p.LatestUpdate),
					};
				}).ToList(),
			});
		}

		public async Task<ServiceAdminResult<ServicePackagesDto>> SavePackageAsync(ServiceCaller caller, int? id, ServicePackageSaveDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			var name = QuoteRules.Normalize(request.Name);
			var text = QuoteRules.Normalize(request.Text);
			var keys = ModuleList.All.Select(m => m.Key).Where(k => request.ServiceKeys?.Contains(k) == true).ToList();
			var errors = new Dictionary<string, string[]>();
			if (name == null) errors["Name"] = ["Required."];
			else if (name.Length > CompanyServiceLimits.PackageName) errors["Name"] = [$"At most {CompanyServiceLimits.PackageName} characters."];
			if (text?.Length > CompanyServiceLimits.PackageText) errors["Text"] = [$"At most {CompanyServiceLimits.PackageText} characters."];
			if (request.ProductId is not > 0) errors["ProductId"] = [ProductRule];
			if (request.MinLicences is not (>= 1 and <= CompanyServiceLimits.MinLicencesMax)) errors["MinLicences"] = ["Enter a whole number from 1."];
			if (keys.Count == 0) errors["ServiceKeys"] = ["Choose at least one service."];
			if (id != null && request.Version == null) errors["Version"] = ["Load the packages again."];
			if (errors.Count > 0) return new(ServiceAdminOutcome.Invalid, Errors: errors);
			var productId = request.ProductId!.Value;
			var ownerId = caller.CompanyId;

			ServiceAdminResult<ServicePackagesDto>? refused;
			try
			{
				refused = await StockTransactions.RunAsync<ServiceAdminResult<ServicePackagesDto>?>(repository, async () =>
				{
					await ServiceLocks.PricingAsync(repository, cancellationToken);
					CompanyServicePackage? package = null;
					if (id != null)
					{
						package = await repository.GetQueryable<CompanyServicePackage>(p => p.Id == id && p.OwnerCompanyId == ownerId).SingleOrDefaultAsync(cancellationToken);
						if (package == null) return (ServiceAdminOutcome.PackageNotFound, false);
						if (request.Version != DocumentRules.VersionOf(package.LatestUpdate)) return (ServiceAdminOutcome.Changed, false);
					}
					// The name is unique, so a repeated create is refused and makes no second package.
					var lower = name!.ToLower();
					if (await repository.GetQueryable<CompanyServicePackage>(p => p.OwnerCompanyId == ownerId && p.Id != (id ?? 0) && p.Name.ToLower() == lower).AnyAsync(cancellationToken))
						return (new ServiceAdminResult<ServicePackagesDto>(ServiceAdminOutcome.Invalid, Errors: One("Name", "Another package has this name.")), false);
					var products = await CatalogAsync(ownerId, cancellationToken);
					if (package?.ProductId != productId && products.GetValueOrDefault(productId)?.IsSellable != true)
						return (new ServiceAdminResult<ServicePackagesDto>(ServiceAdminOutcome.Invalid, Errors: One("ProductId", ProductRule)), false);
					string Describe(CompanyServicePackage p) =>
						$"{p.Name}, {products.GetValueOrDefault(p.ProductId)?.Name ?? p.ProductId.ToString()}, from {p.MinLicences}, {(p.IsActive ? "active" : "inactive")}: {string.Join(", ", p.ServiceKeys.Select(ModuleList.NameOf))}";
					var now = Now;
					var before = package == null ? null : Describe(package);
					if (package == null)
					{
						package = new CompanyServicePackage { OwnerCompanyId = ownerId, CreationDate = now };
						repository.Create(package);
					}
					package.Name = name!;
					package.Text = text;
					package.ProductId = productId;
					package.MinLicences = request.MinLicences!.Value;
					package.IsActive = request.IsActive ?? true;
					package.ServiceKeys = keys;
					var after = Describe(package);
					await repository.SaveAsync(cancellationToken);
					Log(ownerId, null, null, package.Id, CompanyServiceChangeKind.Package, before, after, caller.UserId, now);
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.ServicePricingChanged,
						$"Package {package.Name} {(before == null ? "added" : "changed")}", new { old = before, @new = after });
					await repository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { refused = ServiceAdminOutcome.Changed; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return refused ?? await PackagesAsync(ownerId, cancellationToken);
		}

		// ---- Accounts ----

		public async Task<ServiceAdminResult<List<AccountPlanDto>>> PlansAsync(int callerCompanyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			var rows = await (from a in repository.GetQueryable<CompanyAccountPackage>(a => a.OwnerCompanyId == callerCompanyId && a.EndedDate == null).AsNoTracking()
							  join p in repository.GetQueryable<CompanyServicePackage>().AsNoTracking() on a.PackageId equals p.Id
							  select new AccountPlanDto { CompanyId = a.CompanyId, PackageName = p.Name }).ToListAsync(cancellationToken);
			return new(ServiceAdminOutcome.Done, rows);
		}

		/// <summary>The stale-edit token of an account: its newest package or service row.</summary>
		private async Task<long> VersionAsync(int companyId, CancellationToken cancellationToken)
		{
			var package = await repository.GetQueryable<CompanyAccountPackage>(a => a.CompanyId == companyId).MaxAsync(a => (DateTime?)a.LatestUpdate, cancellationToken);
			var grant = await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId).MaxAsync(g => (DateTime?)g.LatestUpdate, cancellationToken);
			var latest = package > grant || grant == null ? package : grant;
			return latest == null ? 0 : DocumentRules.VersionOf(latest.Value);
		}

		public async Task<ServiceAdminResult<AccountServicesDto>> AccountAsync(int callerCompanyId, int companyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			if (!await IsAccountAsync(callerCompanyId, companyId, cancellationToken)) return ServiceAdminOutcome.AccountNotFound;
			var name = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken) ?? "";
			var version = await VersionAsync(companyId, cancellationToken);
			var states = await access.ReadAsync(companyId, cancellationToken);
			var own = await repository.GetQueryable<CompanyAccountPackage>(a => a.OwnerCompanyId == callerCompanyId && a.CompanyId == companyId && a.EndedDate == null).AsNoTracking()
				.SingleOrDefaultAsync(cancellationToken);
			var packages = await repository.GetQueryable<CompanyServicePackage>(p => p.OwnerCompanyId == callerCompanyId).AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
			var package = own == null ? null : packages.FirstOrDefault(p => p.Id == own.PackageId);
			var today = await TodayAsync(callerCompanyId, cancellationToken);
			var charges = await repository.GetQueryable<BillingRecurringCharge>(c => c.SellerCompanyId == callerCompanyId && c.BuyerCompanyId == companyId && (c.StoppedFrom == null || c.StoppedFrom > today))
				.AsNoTracking().Select(c => new { c.Id, c.ProductId, c.MonthlyAmount }).ToListAsync(cancellationToken);
			var zoneId = await settings.GetTimeZoneIdAsync(callerCompanyId, cancellationToken);
			var zone = !string.IsNullOrEmpty(zoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var found) ? found : TimeZoneInfo.Utc;
			var packageCharges = package == null ? [] : charges.Where(c => c.ProductId == package.ProductId).ToList();
			return new(ServiceAdminOutcome.Done, new AccountServicesDto
			{
				CompanyId = companyId, Name = name, Version = version, PackageId = own?.PackageId, PackageName = package?.Name,
				FromDate = own == null ? null : DateTime.SpecifyKind(own.FromDate, DateTimeKind.Utc),
				PackageMonthly = packageCharges.Count == 0 ? null : packageCharges.Sum(c => c.MonthlyAmount),
				Packages = packages.Where(p => p.IsActive).Select(p => new AccountPackageOptionDto { Id = p.Id, Name = p.Name }).ToList(),
				Services = states.Select(s =>
				{
					var ids = s.Orders.Where(o => o.ChargeId != null).Select(o => o.ChargeId!.Value).ToHashSet();
					var mine = charges.Where(c => ids.Contains(c.Id)).ToList();
					return new AccountServiceDto
					{
						Key = s.Key, Name = ModuleList.NameOf(s.Key), Basis = s.Basis, IsPriced = s.IsPriced, IsAvailable = s.IsAvailable, IsOn = s.IsOn, HasNoCharge = s.HasNoCharge,
						TrialLastDay = s.TrialEndsAt is { } ends ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ends, DateTimeKind.Utc).AddTicks(-1), zone)) : null,
						Monthly = mine.Count == 0 ? null : mine.Sum(c => c.MonthlyAmount),
					};
				}).ToList(),
			});
		}

		/// <summary>The keys the account has from this operator's packages.</summary>
		private async Task<List<CompanyServiceGrant>> PackageGrantsAsync(int ownerId, int companyId, CancellationToken cancellationToken)
		{
			var mine = repository.GetQueryable<CompanyServicePackage>(p => p.OwnerCompanyId == ownerId).Select(p => p.Id);
			return await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.EndedDate == null && g.BasisId == CompanyServiceBasis.Package && mine.Contains(g.PackageId!.Value))
				.ToListAsync(cancellationToken);
		}

		public async Task<ServiceAdminResult<PackagePreviewDto>> PackagePreviewAsync(int callerCompanyId, int companyId, int? packageId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			if (!await IsAccountAsync(callerCompanyId, companyId, cancellationToken)) return ServiceAdminOutcome.AccountNotFound;
			var keys = new List<string>();
			if (packageId != null)
			{
				var package = await repository.GetQueryable<CompanyServicePackage>(p => p.Id == packageId && p.OwnerCompanyId == callerCompanyId && p.IsActive).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				if (package == null) return ServiceAdminOutcome.PackageNotFound;
				keys = package.ServiceKeys;
			}
			var held = (await PackageGrantsAsync(callerCompanyId, companyId, cancellationToken)).Select(g => g.ServiceKey).ToHashSet();
			var states = await access.ReadAsync(companyId, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return new(ServiceAdminOutcome.Done, new PackagePreviewDto
			{
				Added = keys.Where(k => !held.Contains(k)).ToList(),
				// Pauses: priced, had only through the old package.
				Pausing = states.Where(s => held.Contains(s.Key) && !keys.Contains(s.Key) && s.IsPriced && s.Basis == ServiceBasisName.Package && s.Orders.Count == 0 && !(s.TrialEndsAt > Now))
					.Select(s => s.Key).ToList(),
				PaidSeparately = states.Where(s => keys.Contains(s.Key) && s.Orders.Count > 0).Select(s => s.Key).ToList(),
			});
		}

		public async Task<ServiceAdminResult<AccountServicesDto>> SetPackageAsync(ServiceCaller caller, int companyId, AccountPackageSaveDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			if (request.Version == null) return new(ServiceAdminOutcome.Invalid, Errors: One("Version", "Load the account again."));
			var ownerId = caller.CompanyId;

			ServiceAdminResult<AccountServicesDto>? refused;
			try
			{
				refused = await StockTransactions.RunAsync<ServiceAdminResult<AccountServicesDto>?>(repository, async () =>
				{
					await ServiceLocks.CompanyAsync(repository, companyId, cancellationToken);
					if (!await IsAccountAsync(ownerId, companyId, cancellationToken)) return (ServiceAdminOutcome.AccountNotFound, false);
					if (request.Version != await VersionAsync(companyId, cancellationToken)) return (ServiceAdminOutcome.Changed, false);
					CompanyServicePackage? package = null;
					if (request.PackageId is { } packageId)
					{
						package = await repository.GetQueryable<CompanyServicePackage>(p => p.Id == packageId && p.OwnerCompanyId == ownerId && p.IsActive).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
						if (package == null) return (ServiceAdminOutcome.PackageNotFound, false);
					}
					var row = await repository.GetQueryable<CompanyAccountPackage>(a => a.OwnerCompanyId == ownerId && a.CompanyId == companyId && a.EndedDate == null).SingleOrDefaultAsync(cancellationToken);
					var grants = await PackageGrantsAsync(ownerId, companyId, cancellationToken);
					var keys = package?.ServiceKeys ?? [];
					// The same package with the same services is no change.
					if (row?.PackageId == package?.Id && grants.Select(g => g.ServiceKey).ToHashSet().SetEquals(keys)) return (null, false);
					var now = Now;
					var oldName = row == null ? null : await repository.GetQueryable<CompanyServicePackage>(p => p.Id == row.PackageId).AsNoTracking().Select(p => p.Name).SingleAsync(cancellationToken);
					if (row != null) { row.EndedDate = now; row.EndedByUserId = caller.UserId; }
					foreach (var grant in grants) { grant.EndedDate = now; grant.EndedByUserId = caller.UserId; }
					// The old rows are ended first: one open row per account and per service.
					await repository.SaveAsync(cancellationToken);
					if (package != null)
					{
						repository.Create(new CompanyAccountPackage { OwnerCompanyId = ownerId, CompanyId = companyId, PackageId = package.Id, FromDate = now, SetByUserId = caller.UserId });
						// A service another operator's package already gives stays as it is.
						var taken = await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.EndedDate == null && g.BasisId == CompanyServiceBasis.Package)
							.Select(g => g.ServiceKey).ToListAsync(cancellationToken);
						foreach (var key in keys.Except(taken))
							repository.Create(new CompanyServiceGrant
							{
								CompanyId = companyId, ServiceKey = key, BasisId = CompanyServiceBasis.Package, PackageId = package.Id, CreatedByUserId = caller.UserId, CreationDate = now,
							});
					}
					var account = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
					var after = package == null ? null : $"{package.Name}: {string.Join(", ", keys.Select(ModuleList.NameOf))}";
					Log(ownerId, companyId, null, package?.Id, CompanyServiceChangeKind.AccountPackage, oldName, after, caller.UserId, now);
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.AccountServicesChanged,
						$"{account}: package {oldName ?? "none"} to {package?.Name ?? "none"}", new { account, old = oldName, @new = after });
					await repository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { refused = ServiceAdminOutcome.Changed; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return refused ?? await AccountAsync(ownerId, companyId, cancellationToken);
		}

		public async Task<ServiceAdminResult<AccountServicesDto>> SetNoChargeAsync(ServiceCaller caller, int companyId, string key, AccountNoChargeDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(caller.CompanyId, cancellationToken)) return ServiceAdminOutcome.NotSiteOwner;
			if (ModuleList.Find(key) == null) return ServiceAdminOutcome.ModuleNotFound;
			if (request.Given is not { } given || request.Version == null) return new(ServiceAdminOutcome.Invalid, Errors: One("Version", "Load the account again."));
			var ownerId = caller.CompanyId;

			ServiceAdminResult<AccountServicesDto>? refused;
			try
			{
				refused = await StockTransactions.RunAsync<ServiceAdminResult<AccountServicesDto>?>(repository, async () =>
				{
					await ServiceLocks.CompanyAsync(repository, companyId, cancellationToken);
					if (!await IsAccountAsync(ownerId, companyId, cancellationToken)) return (ServiceAdminOutcome.AccountNotFound, false);
					// Only a service this operator has priced.
					if (!await repository.GetQueryable<CompanyServiceOffer>(o => o.ServiceKey == key && o.OwnerCompanyId == ownerId && o.PricedAt != null).AnyAsync(cancellationToken))
						return (ServiceAdminOutcome.ModuleNotFound, false);
					if (request.Version != await VersionAsync(companyId, cancellationToken)) return (ServiceAdminOutcome.Changed, false);
					var row = await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.ServiceKey == key && g.BasisId == CompanyServiceBasis.NoCharge && g.EndedDate == null)
						.SingleOrDefaultAsync(cancellationToken);
					if ((row != null) == given) return (null, false);
					var now = Now;
					if (row != null) { row.EndedDate = now; row.EndedByUserId = caller.UserId; }
					else repository.Create(new CompanyServiceGrant { CompanyId = companyId, ServiceKey = key, BasisId = CompanyServiceBasis.NoCharge, CreatedByUserId = caller.UserId, CreationDate = now });
					var account = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
					Log(ownerId, companyId, key, null, given ? CompanyServiceChangeKind.NoChargeGiven : CompanyServiceChangeKind.NoChargeEnded, given ? null : "no charge", given ? "no charge" : null, caller.UserId, now);
					PaymentSettings.Audit(repository, caller.UserId, ownerId, caller.SessionId, now, AuditActionTypeSeed.AccountServicesChanged,
						$"{account}: {ModuleList.NameOf(key)} {(given ? "included at no charge" : "no longer included at no charge")}", new { account, service = ModuleList.NameOf(key), given });
					await repository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { refused = ServiceAdminOutcome.Changed; }
			finally { repository.DbContext.ChangeTracker.Clear(); }
			return refused ?? await AccountAsync(ownerId, companyId, cancellationToken);
		}
	}
}
