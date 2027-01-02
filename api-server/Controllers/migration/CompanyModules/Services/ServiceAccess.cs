using api_server.BillingManagement;
using api_server.CompanySettings;
using db_model.BillingManagement;
using db_model.CompanyModules;
using db_model.DemoAccounts;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyModules
{
	/// <summary>
	/// The advisory locks of the services of a company. Order: the pricing lock (shared by every write of one company, exclusive for the first price of a
	/// service), then the company. The request lock has its own key because a request takes a document number while it holds it, and an order takes the
	/// company lock while it holds the numbers.
	/// </summary>
	public static class ServiceLocks
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the services of one company. The second key is the company id.</summary>
		private const int Company = 0x4D4F4455; // "MODU"
		private const int Pricing = 0x53565052; // "SVPR"
		private const int Request = 0x53565251; // "SVRQ"

		public static async Task CompanyAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared({Pricing}, 0)", cancellationToken);
			await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Company}, {companyId})", cancellationToken);
		}

		/// <summary>Only keeps a first price or a product change from running at the same time.</summary>
		public static Task PricingSharedAsync(IRepository repository, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared({Pricing}, 0)", cancellationToken);

		public static Task PricingAsync(IRepository repository, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Pricing}, 0)", cancellationToken);

		/// <summary>One request of a company at a time, across the transaction of the quote. The connection stays open until the answer is disposed.</summary>
		public static async Task<IAsyncDisposable> RequestAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var db = repository.DbContext.Database;
			await db.OpenConnectionAsync(cancellationToken);
			try { await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock({Request}, {companyId})", cancellationToken); }
			catch { await db.CloseConnectionAsync(); throw; }
			return new Held(repository, companyId);
		}

		private sealed class Held(IRepository repository, int companyId) : IAsyncDisposable
		{
			public async ValueTask DisposeAsync()
			{
				var db = repository.DbContext.Database;
				try { await db.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock({Request}, {companyId})"); }
				finally { await db.CloseConnectionAsync(); }
			}
		}
	}

	public static class ServiceBasisName
	{
		public const string Demo = "demo";
		public const string NoCharge = "noCharge";
		public const string Package = "package";
		public const string Order = "order";
		public const string Trial = "trial";
		/// <summary>Never priced.</summary>
		public const string Free = "free";
		/// <summary>Priced, and the company has nothing that gives it.</summary>
		public const string None = "none";
	}

	/// <summary>An order that gives a service: not cancelled, and its charge not yet started or not stopped.</summary>
	public sealed record ServiceOrderLine(string Key, int LineId, int SellerCompanyId, int? QuoteId, int? ChargeId);

	public sealed class ServiceState
	{
		public required string Key { get; init; }
		public bool IsPriced { get; init; }
		public bool IsAvailable { get; init; }
		/// <summary>The company's switch is on and the service is available.</summary>
		public bool IsOn { get; init; }
		/// <summary>A <see cref="ServiceBasisName"/>.</summary>
		public required string Basis { get; init; }
		/// <summary>The latest switch of the service; null when it was never switched.</summary>
		public CompanyModuleEvent? Switch { get; init; }
		public int? PackageId { get; init; }
		public DateTime? TrialEndsAt { get; init; }
		public List<ServiceOrderLine> Orders { get; init; } = [];
		public bool HasNoCharge { get; init; }
	}

	public interface IServiceAccess
	{
		/// <summary>What the company has of every service of <see cref="ModuleList"/>. The only rule of availability.</summary>
		Task<List<ServiceState>> ReadAsync(int companyId, CancellationToken cancellationToken);

		/// <summary>The services the menu of the company leaves out. Empty when it cannot be read: the menu is whole, not missing.</summary>
		Task<HashSet<string>> HiddenAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class ServiceAccess(IRepository repository, ICompanySettingsService settings, TimeProvider time, ILogger<ServiceAccess> logger) : IServiceAccess
	{
		public async Task<HashSet<string>> HiddenAsync(int companyId, CancellationToken cancellationToken)
		{
			try
			{
				// While no service has a price, the switches alone decide.
				if (!await repository.GetQueryable<CompanyServiceOffer>(o => o.PricedAt != null).AnyAsync(cancellationToken))
					return (await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken)).Where(e => !e.IsOn).Select(e => e.ModuleKey).ToHashSet();
				return (await ReadAsync(companyId, cancellationToken)).Where(s => !s.IsOn).Select(s => s.Key).ToHashSet();
			}
			catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				logger.LogError(ex, "The services of company {CompanyId} could not be read", companyId);
				return [];
			}
		}

		public async Task<List<ServiceState>> ReadAsync(int companyId, CancellationToken cancellationToken)
		{
			var priced = (await repository.GetQueryable<CompanyServiceOffer>(o => o.PricedAt != null).AsNoTracking().Select(o => o.ServiceKey).ToListAsync(cancellationToken)).ToHashSet();
			var switches = await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken);
			var grants = await repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.EndedDate == null).AsNoTracking().ToListAsync(cancellationToken);
			var orders = grants.Any(g => g.BasisId == CompanyServiceBasis.Order) ? await OrdersAsync(companyId, cancellationToken) : [];
			var demo = await IsRunningDemoAsync(companyId, cancellationToken);
			var now = time.GetUtcNow().UtcDateTime;
			return ModuleList.All.Select(module =>
			{
				var key = module.Key;
				var row = switches.FirstOrDefault(e => e.ModuleKey == key);
				var noCharge = grants.Any(g => g.ServiceKey == key && g.BasisId == CompanyServiceBasis.NoCharge);
				var package = grants.FirstOrDefault(g => g.ServiceKey == key && g.BasisId == CompanyServiceBasis.Package);
				var trial = grants.FirstOrDefault(g => g.ServiceKey == key && g.BasisId == CompanyServiceBasis.Trial);
				var own = orders.Where(o => o.Key == key).ToList();
				var running = trial?.TrialEndsAt > now;
				var isPriced = priced.Contains(key);
				var basis = demo ? ServiceBasisName.Demo : noCharge ? ServiceBasisName.NoCharge : package != null ? ServiceBasisName.Package
					: own.Count > 0 ? ServiceBasisName.Order : running ? ServiceBasisName.Trial : isPriced ? ServiceBasisName.None : ServiceBasisName.Free;
				var available = basis != ServiceBasisName.None;
				return new ServiceState
				{
					Key = key, IsPriced = isPriced, IsAvailable = available, IsOn = available && (row?.IsOn ?? true), Basis = basis, Switch = row,
					PackageId = package?.PackageId, TrialEndsAt = trial?.TrialEndsAt, Orders = own, HasNoCharge = noCharge,
				};
			}).ToList();
		}

		private async Task<List<ServiceOrderLine>> OrdersAsync(int companyId, CancellationToken cancellationToken)
		{
			var rows = await (from g in repository.GetQueryable<CompanyServiceGrant>(g => g.CompanyId == companyId && g.EndedDate == null && g.BasisId == CompanyServiceBasis.Order).AsNoTracking()
							  join l in repository.GetQueryable<BillingDocumentLine>().AsNoTracking() on g.OrderLineId equals (int?)l.Id
							  join d in repository.GetQueryable<BillingDocument>(d => d.StatusId != BillingDocumentStatus.Cancelled).AsNoTracking() on l.DocumentId equals d.Id
							  join c0 in repository.GetQueryable<BillingRecurringCharge>().AsNoTracking() on l.Id equals c0.OrderLineId into charges
							  from c in charges.DefaultIfEmpty()
							  join p0 in repository.GetQueryable<BillingOrderLineProgress>().AsNoTracking() on l.Id equals p0.LineId into progresses
							  from p in progresses.DefaultIfEmpty()
							  // A line without a charge whose units all came back will never get one.
							  where c != null || p == null || p.ReturnedUnits < l.Quantity
							  select new { g.ServiceKey, LineId = l.Id, d.SellerCompanyId, d.SourceQuoteId, ChargeId = c == null ? (int?)null : c.Id, StoppedFrom = c == null ? null : c.StoppedFrom })
				.ToListAsync(cancellationToken);
			var today = new Dictionary<int, DateOnly>();
			var result = new List<ServiceOrderLine>();
			foreach (var r in rows)
			{
				if (r.StoppedFrom is { } stopped)
				{
					if (!today.TryGetValue(r.SellerCompanyId, out var day)) today[r.SellerCompanyId] = day = await TodayAsync(r.SellerCompanyId, cancellationToken);
					if (stopped <= day) continue;
				}
				result.Add(new ServiceOrderLine(r.ServiceKey, r.LineId, r.SellerCompanyId, r.SourceQuoteId, r.ChargeId));
			}
			return result;
		}

		private async Task<bool> IsRunningDemoAsync(int companyId, CancellationToken cancellationToken)
		{
			var demo = await repository.GetQueryable<DemoAccount>(d => d.CompanyId == companyId && d.EndedDate == null).AsNoTracking()
				.Select(d => new { d.OwnerCompanyId, d.LastDay }).FirstOrDefaultAsync(cancellationToken);
			return demo != null && demo.LastDay >= await TodayAsync(demo.OwnerCompanyId, cancellationToken);
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);
	}

	/// <summary>What an order does to the services of its buyer. No figure and no charge is touched.</summary>
	public static class ServiceOrders
	{
		/// <summary>
		/// Inside the transaction that made the order, after its lines have ids: each recurring line whose product is the product of an offer gives the
		/// buyer that service, and switches it on when it was switched off.
		/// </summary>
		public static async Task LinkAsync(IRepository repository, BillingDocument order, int userId, DateTime now, CancellationToken cancellationToken)
		{
			var lines = order.Lines.Where(l => l.IsRecurring && l.ProductId != null).ToList();
			if (lines.Count == 0) return;
			// Taken before the offers are read, so that a price set at the same moment cannot miss this order.
			await ServiceLocks.PricingSharedAsync(repository, cancellationToken);
			var ids = lines.Select(l => (int)l.ProductId!).ToList();
			var sellerId = order.SellerCompanyId;
			var offers = await repository.GetQueryable<CompanyServiceOffer>(o => o.OwnerCompanyId == sellerId && o.PricedAt != null && ids.Contains(o.ProductId)).AsNoTracking()
				.ToListAsync(cancellationToken);
			if (offers.Count == 0) return;
			var companyId = (int)order.BuyerCompanyId;
			await ServiceLocks.CompanyAsync(repository, companyId, cancellationToken);
			var switches = await CompanyModuleStates.LatestAsync(repository, companyId, cancellationToken);
			var switchedOn = new HashSet<string>();
			foreach (var line in lines)
			{
				var offer = offers.FirstOrDefault(o => o.ProductId == line.ProductId);
				if (offer == null) continue;
				repository.Create(new CompanyServiceGrant
				{
					CompanyId = companyId, ServiceKey = offer.ServiceKey, BasisId = CompanyServiceBasis.Order, OrderLineId = line.Id, CreatedByUserId = userId, CreationDate = now,
				});
				if (switches.Any(e => e.ModuleKey == offer.ServiceKey && !e.IsOn) && switchedOn.Add(offer.ServiceKey))
					repository.Create(new CompanyModuleEvent { CompanyId = companyId, ModuleKey = offer.ServiceKey, IsOn = true, ChangedByUserId = userId, ChangedDate = now });
			}
			await repository.SaveAsync(cancellationToken);
		}
	}
}
