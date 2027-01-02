using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using api_server.Notifications;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.CompanyModules;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyModules
{
	public enum ServiceOutcome
	{
		Done,
		ModuleNotFound,
		Invalid,
		ServiceNotAvailable,
		TrialNotAvailable,
		NotAnAccount,
		NoPriceSet,
		AlreadyIncluded,
		AlreadyRequested,
		QuickOrderLimit,
		NothingToStop,
		StopAlreadyAsked,
	}

	public interface ICompanyServicesService
	{
		/// <summary>The cards of the Connections page: what the company has of each service and what it can do about it. Only the caller's own company.</summary>
		Task<(List<CompanyModuleDto> Modules, CheaperPackageDto? Cheaper)> CardsAsync(int companyId, CancellationToken cancellationToken);
		Task<CompanyPlanDto> PlanAsync(int companyId, CancellationToken cancellationToken);
		Task<ServiceOutcome> StartTrialAsync(int companyId, int userId, string key, CancellationToken cancellationToken);
		/// <summary>A Quick Order request for the product of the service. It charges nothing.</summary>
		Task<ServiceOutcome> RequestAsync(int companyId, int userId, string key, int quantity, CancellationToken cancellationToken);
		/// <summary>One notice to the seller. It stops nothing.</summary>
		Task<ServiceOutcome> AskStopAsync(int companyId, int userId, string key, CancellationToken cancellationToken);
	}

	public sealed class CompanyServicesService(IRepository repository, IServiceAccess services, IQuickOrderService quickOrder, ICompanySettingsService settings, TimeProvider time) : ICompanyServicesService
	{
		private static readonly TimeSpan StopAskedFor = TimeSpan.FromHours(24);

		public async Task<(List<CompanyModuleDto> Modules, CheaperPackageDto? Cheaper)> CardsAsync(int companyId, CancellationToken cancellationToken)
		{
			var states = await services.ReadAsync(companyId, cancellationToken);
			var offers = await repository.GetQueryable<CompanyServiceOffer>(o => o.PricedAt != null).AsNoTracking().ToListAsync(cancellationToken);
			var books = await CustomerBooks.ReadAsync(repository, companyId, cancellationToken);
			var sellers = offers.Select(o => o.OwnerCompanyId).Concat(books.Select(b => b.SellerCompanyId)).Distinct().ToList();
			var packages = await repository.GetQueryable<CompanyServicePackage>(p => sellers.Contains(p.OwnerCompanyId) && p.IsActive).AsNoTracking().ToListAsync(cancellationToken);
			var packageIds = states.Where(s => s.PackageId != null).Select(s => s.PackageId!.Value).Distinct().ToList();
			var packageNames = await repository.GetQueryable<CompanyServicePackage>(p => packageIds.Contains(p.Id)).AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
			var products = await ServiceProduct.ReadAsync(repository, offers.Select(o => o.ProductId).Concat(packages.Select(p => p.ProductId)).Distinct().ToList(), cancellationToken);
			var sellerNames = await repository.GetQueryable<Company>(c => sellers.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			var used = await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId).AsNoTracking().Select(g => g.ServiceKey).Distinct().ToListAsync(cancellationToken);
			var since = time.GetUtcNow().UtcDateTime - StopAskedFor;
			var asked = await repository.GetQueryable<CompanyServiceChange>(c => c.CompanyId == companyId && c.KindId == CompanyServiceChangeKind.StopAsked && c.CreationDate > since).AsNoTracking()
				.Select(c => new { c.ServiceKey, c.CreationDate }).ToListAsync(cancellationToken);
			var requested = await OpenRequestsAsync(companyId, offers, cancellationToken);
			var now = time.GetUtcNow().UtcDateTime;
			var zones = new Dictionary<int, TimeZoneInfo>();
			var chargeIds = states.SelectMany(s => s.Orders).Where(o => o.ChargeId != null).Select(o => o.ChargeId!.Value).Distinct().ToList();
			var charges = await repository.GetQueryable<BillingRecurringCharge>(c => chargeIds.Contains(c.Id)).AsNoTracking()
				.Select(c => new RunningCharge(c.Id, c.SellerCompanyId, c.Quantity, c.Unit, c.MonthlyAmount)).ToDictionaryAsync(c => c.Id, cancellationToken);

			var cards = new List<CompanyModuleDto>();
			foreach (var state in states)
			{
				var offer = offers.FirstOrDefault(o => o.ServiceKey == state.Key);
				var product = offer == null ? null : products.GetValueOrDefault(offer.ProductId);
				var card = new CompanyModuleDto
				{
					Key = state.Key, IsOn = state.IsOn, IsAvailable = state.IsAvailable, Basis = state.Basis, IsPriced = state.IsPriced,
					PackageName = state.PackageId is { } packageId ? packageNames.GetValueOrDefault(packageId) : null, IsPaid = state.Orders.Count > 0,
					PaidMonthly = ChargesOf(state, charges) is { Count: > 0 } own ? own.Sum(c => c.MonthlyAmount) : null,
					StopAskedAt = asked.Where(a => a.ServiceKey == state.Key).Select(a => (DateTime?)DateTime.SpecifyKind(a.CreationDate, DateTimeKind.Utc)).Max(),
					IncludedIn = packages.Where(p => p.ServiceKeys.Contains(state.Key)).OrderBy(p => p.Name)
						.Select(p => new ServicePackageOfferDto { Id = p.Id, Name = p.Name, Price = products.GetValueOrDefault(p.ProductId)?.Price, Unit = products.GetValueOrDefault(p.ProductId)?.Unit, MinLicences = p.MinLicences }).ToList(),
				};
				if (offer != null)
				{
					var isAccount = books.Any(b => b.SellerCompanyId == offer.OwnerCompanyId);
					var sellable = product?.IsSellable == true;
					card.SellerName = sellerNames.GetValueOrDefault(offer.OwnerCompanyId);
					card.ProductName = product?.Name;
					card.Price = product?.Price;
					card.Unit = product?.Unit;
					card.Tiers = product?.VolumePrices() ?? [];
					card.CanStartTrial = sellable && offer.IsOffered && offer.TrialDays > 0 && !state.IsAvailable && state.Switch == null && !used.Contains(state.Key);
					var zone = await ZoneAsync(zones, offer.OwnerCompanyId, cancellationToken);
					if (state.TrialEndsAt is { } ends)
					{
						card.TrialLastDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ends, DateTimeKind.Utc).AddTicks(-1), zone));
						card.TrialEnded = ends <= now;
					}
					else if (card.CanStartTrial) card.TrialLastDay = LastDayOfNewTrial(zone, offer.TrialDays);
					card.RequestedAt = requested.TryGetValue(state.Key, out var at) ? at : null;
					// What a package, an order or the operator already gives is not asked for again.
					var wanted = state.Basis is ServiceBasisName.None or ServiceBasisName.Trial;
					card.CanRequest = wanted && sellable && offer.IsOffered && isAccount && card.RequestedAt == null;
					card.ContactSeller = wanted && sellable && offer.IsOffered && !isAccount;
				}
				cards.Add(card);
			}
			return (cards, Cheaper(states, charges, packages, products, books));
		}

		private sealed record RunningCharge(int Id, int SellerCompanyId, decimal Quantity, string Unit, decimal MonthlyAmount);

		private static List<RunningCharge> ChargesOf(ServiceState state, Dictionary<int, RunningCharge> charges) =>
			state.Orders.Where(o => o.ChargeId != null && charges.ContainsKey(o.ChargeId.Value)).Select(o => charges[o.ChargeId!.Value]).ToList();

		private static CheaperPackageDto? Cheaper(List<ServiceState> states, Dictionary<int, RunningCharge> running, List<CompanyServicePackage> packages,
			Dictionary<int, ServiceProduct> products, List<CustomerBooks.Book> books)
		{
			var paid = states.Where(s => s.Orders.Count > 0).ToList();
			// Only when every needed figure exists: a charge that has not started has none yet.
			if (paid.Count == 0 || paid.Any(s => s.Orders.Any(o => o.ChargeId == null))) return null;
			var charges = paid.SelectMany(s => ChargesOf(s, running)).DistinctBy(c => c.Id).ToList();
			if (charges.Count == 0) return null;
			var units = charges.Select(c => c.Unit.Trim().ToLowerInvariant()).Distinct().ToList();
			if (units.Count != 1) return null;
			var monthly = charges.Sum(c => c.MonthlyAmount);
			// The quantities of one service add up (several orders); the package needs as many as the largest service.
			var licences = (int)Math.Ceiling(paid.Max(s => ChargesOf(s, running).DistinctBy(c => c.Id).Sum(c => c.Quantity)));
			var has = states.Where(s => s.PackageId != null).Select(s => s.PackageId!.Value).ToHashSet();
			return packages
				.Where(p => !has.Contains(p.Id) && books.Any(b => b.SellerCompanyId == p.OwnerCompanyId) && charges.All(c => c.SellerCompanyId == p.OwnerCompanyId) && paid.All(s => p.ServiceKeys.Contains(s.Key)))
				.Select(p => (Package: p, Product: products.GetValueOrDefault(p.ProductId)))
				.Where(x => x.Product?.IsSellable == true && x.Product.Unit.Trim().ToLowerInvariant() == units[0])
				.Select(x => new CheaperPackageDto { Name = x.Package.Name, PackageMonthly = x.Product!.MonthlyOf(Math.Max(licences, x.Package.MinLicences)), ServicesMonthly = monthly })
				.Where(x => x.PackageMonthly < monthly).OrderBy(x => x.PackageMonthly).FirstOrDefault();
		}

		/// <summary>When the company asked for the product of each offer and no answer has closed it: its own request, a quote that is open, or a request for a quote.</summary>
		private async Task<Dictionary<string, DateTime>> OpenRequestsAsync(int companyId, List<CompanyServiceOffer> offers, CancellationToken cancellationToken)
		{
			var result = new Dictionary<string, DateTime>();
			if (offers.Count == 0) return result;
			var ids = offers.Select(o => o.ProductId).ToList();
			var quotes = await (from d in repository.GetQueryable<BillingDocument>(d => d.BuyerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Quote
									&& ((d.StatusId == BillingDocumentStatus.Draft && d.IsCustomerRequest) || d.StatusId == BillingDocumentStatus.Sent)).AsNoTracking()
								join l in repository.GetQueryable<BillingDocumentLine>().AsNoTracking() on d.Id equals l.DocumentId
								where l.ProductId != null && ids.Contains((int)l.ProductId!)
								select new { ProductId = (int)l.ProductId!, d.SellerCompanyId, d.StatusId, d.ExpiryDate, d.CreationDate }).ToListAsync(cancellationToken);
			var requests = await (from r in repository.GetQueryable<BillingQuoteRequest>(r => r.BuyerCompanyId == companyId && r.ClosedAt == null).AsNoTracking()
								  join i in repository.GetQueryable<BillingQuoteRequestItem>(i => ids.Contains(i.ProductId)).AsNoTracking() on r.Id equals i.RequestId
								  join q0 in repository.GetQueryable<BillingDocument>().AsNoTracking() on r.QuoteId equals (int?)q0.Id into linked
								  from q in linked.DefaultIfEmpty()
								  select new { i.ProductId, r.SellerCompanyId, r.CreationDate, QuoteStatus = q == null ? (short?)null : q.StatusId }).ToListAsync(cancellationToken);
			var today = new Dictionary<int, DateOnly>();
			var zones = new Dictionary<int, TimeZoneInfo>();
			foreach (var offer in offers)
			{
				var zone = await ZoneAsync(zones, offer.OwnerCompanyId, cancellationToken);
				if (!today.TryGetValue(offer.OwnerCompanyId, out var day)) today[offer.OwnerCompanyId] = day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
				var dates = quotes.Where(q => q.ProductId == offer.ProductId && q.SellerCompanyId == offer.OwnerCompanyId && !DocumentRules.IsExpired(q.StatusId, q.ExpiryDate, day)).Select(q => q.CreationDate)
					// A request whose quote was sent is counted by that quote.
					.Concat(requests.Where(r => r.ProductId == offer.ProductId && r.SellerCompanyId == offer.OwnerCompanyId && (r.QuoteStatus == null || r.QuoteStatus == BillingDocumentStatus.Draft)).Select(r => r.CreationDate))
					.ToList();
				if (dates.Count > 0) result[offer.ServiceKey] = DateTime.SpecifyKind(dates.Min(), DateTimeKind.Utc);
			}
			return result;
		}

		public async Task<CompanyPlanDto> PlanAsync(int companyId, CancellationToken cancellationToken)
		{
			var books = await CustomerBooks.ReadAsync(repository, companyId, cancellationToken);
			var sellers = books.Select(b => b.SellerCompanyId).ToList();
			var own = await repository.GetQueryable<CompanyAccountPackage>(a => a.CompanyId == companyId && a.EndedDate == null).AsNoTracking().OrderBy(a => a.Id).FirstOrDefaultAsync(cancellationToken);
			var operators = repository.GetQueryable<Company>(c => c.PermissionLevelId == CompanyPermissionLevel.SiteOwner).Select(c => c.Id);
			var packages = await repository.GetQueryable<CompanyServicePackage>(p => p.IsActive && (sellers.Contains(p.OwnerCompanyId) || operators.Contains(p.OwnerCompanyId))).AsNoTracking()
				.OrderBy(p => p.Name).ToListAsync(cancellationToken);
			var ownPackage = own == null ? null : await repository.GetQueryable<CompanyServicePackage>(p => p.Id == own.PackageId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var products = await ServiceProduct.ReadAsync(repository, packages.Select(p => p.ProductId).Distinct().ToList(), cancellationToken);
			// The services the account has from its package, which can differ from the package as it is now.
			var held = own == null ? [] : await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.EndedDate == null && g.BasisId == CompanyServiceBasis.Package && g.PackageId == own.PackageId)
				.AsNoTracking().Select(g => g.ServiceKey).ToListAsync(cancellationToken);
			return new CompanyPlanDto
			{
				PackageName = ownPackage?.Name, FromDate = own == null ? null : DateTime.SpecifyKind(own.FromDate, DateTimeKind.Utc), ServiceKeys = held,
				Packages = packages.Select(p =>
				{
					var product = products.GetValueOrDefault(p.ProductId);
					return new CompanyPlanOptionDto
					{
						Id = p.Id, Name = p.Name, Text = p.Text, ServiceKeys = p.ServiceKeys, Price = product?.Price, Unit = product?.Unit, MinLicences = p.MinLicences, ProductId = p.ProductId, SellerCompanyId = p.OwnerCompanyId,
						CanOrder = product?.IsSellable == true && sellers.Contains(p.OwnerCompanyId), IsCurrent = p.Id == own?.PackageId,
					};
				}).ToList(),
			};
		}

		public async Task<ServiceOutcome> StartTrialAsync(int companyId, int userId, string key, CancellationToken cancellationToken)
		{
			if (ModuleList.Find(key) == null) return ServiceOutcome.ModuleNotFound;
			var outcome = await StockTransactions.RunAsync<ServiceOutcome>(repository, async () =>
			{
				await ServiceLocks.CompanyAsync(repository, companyId, cancellationToken);
				var offer = await repository.GetQueryable<CompanyServiceOffer>(o => o.ServiceKey == key && o.PricedAt != null).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
				if (offer == null || !offer.IsOffered || offer.TrialDays < 1) return (ServiceOutcome.TrialNotAvailable, false);
				var product = (await ServiceProduct.ReadAsync(repository, [offer.ProductId], cancellationToken)).GetValueOrDefault(offer.ProductId);
				if (product?.IsSellable != true) return (ServiceOutcome.NoPriceSet, false);
				var state = (await services.ReadAsync(companyId, cancellationToken)).Single(s => s.Key == key);
				if (state.IsAvailable || state.Switch != null || await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.ServiceKey == key).AnyAsync(cancellationToken))
					return (ServiceOutcome.TrialNotAvailable, false);
				var zone = await ZoneAsync([], offer.OwnerCompanyId, cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				var lastDay = LastDayOfNewTrial(zone, offer.TrialDays);
				var midnight = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
				if (zone.IsInvalidTime(midnight)) midnight = midnight.AddHours(1);
				repository.Create(new CompanyServiceGrant
				{
					CompanyId = companyId, ServiceKey = key, BasisId = CompanyServiceBasis.Trial, TrialEndsAt = TimeZoneInfo.ConvertTimeToUtc(midnight, zone), CreationDate = now, CreatedByUserId = userId,
				});
				repository.Create(new CompanyServiceChange
				{
					OwnerCompanyId = offer.OwnerCompanyId, CompanyId = companyId, ServiceKey = key, KindId = CompanyServiceChangeKind.TrialStarted, NewValue = $"last day {lastDay:yyyy-MM-dd}",
					UserId = userId, CreationDate = now,
				});
				await repository.SaveAsync(cancellationToken);
				return (ServiceOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return outcome;
		}

		public async Task<ServiceOutcome> RequestAsync(int companyId, int userId, string key, int quantity, CancellationToken cancellationToken)
		{
			if (ModuleList.Find(key) == null) return ServiceOutcome.ModuleNotFound;
			if (quantity < 1 || quantity > QuoteLimits.MaxQuantity) return ServiceOutcome.Invalid;
			await using var held = await ServiceLocks.RequestAsync(repository, companyId, cancellationToken);
			// Everything is read under the lock: a second click waits here and finds the first request.
			var offer = await repository.GetQueryable<CompanyServiceOffer>(o => o.ServiceKey == key && o.PricedAt != null).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (offer == null || !offer.IsOffered) return ServiceOutcome.NoPriceSet;
			var product = (await ServiceProduct.ReadAsync(repository, [offer.ProductId], cancellationToken)).GetValueOrDefault(offer.ProductId);
			if (product?.IsSellable != true) return ServiceOutcome.NoPriceSet;
			var state = (await services.ReadAsync(companyId, cancellationToken)).Single(s => s.Key == key);
			if (state.Basis is not (ServiceBasisName.None or ServiceBasisName.Trial)) return ServiceOutcome.AlreadyIncluded;
			if ((await OpenRequestsAsync(companyId, [offer], cancellationToken)).ContainsKey(key)) return ServiceOutcome.AlreadyRequested;
			var context = await quickOrder.GetContextAsync(companyId, userId, offer.OwnerCompanyId, cancellationToken);
			if (context.Outcome == OrderOutcome.NotAnAccount) return ServiceOutcome.NotAnAccount;
			var contact = context.Value!.Contact;
			// Never the sign-in name: this person does not see what is sent.
			var name = (await PersonNames.ReadAsync(repository, [userId], cancellationToken)).GetValueOrDefault(userId) ?? "Name not given";
			// This call skips the checks of the request model, so the contact is cut to its limits here.
			static string Cut(string? value, int limit) => value?.Trim() is { Length: var length } text ? length > limit ? text[..limit] : text : "";
			var answer = await quickOrder.SubmitAsync(companyId, userId, new QuickOrderCreateDto
			{
				SellerCompanyId = offer.OwnerCompanyId, ProductId = offer.ProductId, Quantity = quantity,
				ContactName = Cut(name, OrderLimits.QuickContactName), ContactEmail = Cut(contact.Email, OrderLimits.QuickEmail), ContactPhone = Cut(contact.Phone, OrderLimits.QuickPhone), Notes = $"Requested on Connections: {ModuleList.NameOf(key)}",
			}, cancellationToken);
			return answer.Outcome switch
			{
				OrderOutcome.Done => ServiceOutcome.Done,
				OrderOutcome.NotAnAccount => ServiceOutcome.NotAnAccount,
				OrderOutcome.QuickOrderLimit => ServiceOutcome.QuickOrderLimit,
				_ => ServiceOutcome.NoPriceSet,
			};
		}

		public async Task<ServiceOutcome> AskStopAsync(int companyId, int userId, string key, CancellationToken cancellationToken)
		{
			if (ModuleList.Find(key) == null) return ServiceOutcome.ModuleNotFound;
			var outcome = await StockTransactions.RunAsync<ServiceOutcome>(repository, async () =>
			{
				await ServiceLocks.CompanyAsync(repository, companyId, cancellationToken);
				var state = (await services.ReadAsync(companyId, cancellationToken)).Single(s => s.Key == key);
				if (state.Orders.Count == 0) return (ServiceOutcome.NothingToStop, false);
				var now = time.GetUtcNow().UtcDateTime;
				var since = now - StopAskedFor;
				if (await repository.GetQueryable<CompanyServiceChange>(c => c.CompanyId == companyId && c.ServiceKey == key && c.KindId == CompanyServiceChangeKind.StopAsked && c.CreationDate > since)
					.AnyAsync(cancellationToken)) return (ServiceOutcome.StopAlreadyAsked, false);
				var company = await PageNotices.CompanyAsync(repository, companyId, cancellationToken);
				foreach (var order in state.Orders.GroupBy(o => o.SellerCompanyId).Select(g => g.OrderByDescending(o => o.LineId).First()))
				{
					repository.Create(new CompanyServiceChange { OwnerCompanyId = order.SellerCompanyId, CompanyId = companyId, ServiceKey = key, KindId = CompanyServiceChangeKind.StopAsked, UserId = userId, CreationDate = now });
					var target = order.QuoteId is { } quoteId ? NoticePage.SellerOrders.Record("quote", quoteId) : NoticePage.SellerOrders.Address;
					await PageNotices.TellAsync(repository, NoticePage.SellerOrders, order.SellerCompanyId, userId, "Stop of a monthly charge asked",
						[$"Customer {company}", $"Service {ModuleList.NameOf(key)}"], target, now, cancellationToken);
				}
				await repository.SaveAsync(cancellationToken);
				return (ServiceOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return outcome;
		}

		private DateOnly LastDayOfNewTrial(TimeZoneInfo zone, int days) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime).AddDays(days);

		private async Task<TimeZoneInfo> ZoneAsync(Dictionary<int, TimeZoneInfo> known, int companyId, CancellationToken cancellationToken)
		{
			if (known.TryGetValue(companyId, out var zone)) return zone;
			var id = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			// An id the machine does not know counts as UTC, as in CompanyToday.
			return known[companyId] = !string.IsNullOrEmpty(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var found) ? found : TimeZoneInfo.Utc;
		}
	}
}
