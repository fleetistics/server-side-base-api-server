namespace api_server.MapWeather
{
	/// <summary>
	/// The address parts of a company location, in the shape of a structured geocoder search (<c>exs.Geocoding.GeoSearchRequest</c>: Street, City, State, PostalCode, Country).
	/// The stored address has no country column, so <see cref="Country"/> is null until one exists; a geocoder then has to guess it from the rest.
	/// </summary>
	public sealed record CompanyAddress(string? Street, string? City, string? State, string? PostalCode, string? Country)
	{
		/// <summary>False when no part has any text: nothing to look up.</summary>
		public bool HasText => !string.IsNullOrWhiteSpace(Street) || !string.IsNullOrWhiteSpace(City) || !string.IsNullOrWhiteSpace(State)
			|| !string.IsNullOrWhiteSpace(PostalCode) || !string.IsNullOrWhiteSpace(Country);
	}

	/// <summary>
	/// Turns a company address into coordinates, for the forecast of "All assets" when the company has no stored coordinates (companyMapWeather_v2_plan.md). Returns null when nothing was found;
	/// may throw (the caller treats that as nothing found). The result is NOT written back to the stored columns: that waits for the geocoding provider's storage terms.
	/// The default implementation finds nothing; the real one is an adapter on <c>IGeocoder.SearchAsync</c> (structured search, normal usage, limit 1) that is registered only when geocoding is enabled.
	/// </summary>
	public interface ICompanyAddressLocator
	{
		Task<(double Latitude, double Longitude)?> LocateAsync(CompanyAddress address, CancellationToken cancellationToken);
	}

	/// <summary>Finds nothing: the behaviour until a geocoder is wired in.</summary>
	public sealed class NoCompanyAddressLocator : ICompanyAddressLocator
	{
		public Task<(double Latitude, double Longitude)?> LocateAsync(CompanyAddress address, CancellationToken cancellationToken) =>
			Task.FromResult<(double Latitude, double Longitude)?>(null);
	}

	/// <summary>
	/// The result of <see cref="ICompanyAddressLocator"/> per company and address, in memory: a burst of requests for the same company makes one lookup (also while it is still running),
	/// a place is kept <see cref="FoundFor"/>, "nothing" and failures <see cref="NothingFor"/>. The address is part of the key, so an edited address is looked up again at once.
	/// The lookup has its own time limit and is not cancelled by one caller's cancellation. One log line per lookup: the company id and the outcome, never the address or a key.
	/// </summary>
	public sealed class CompanyAddressPlaceCache
	{
		public static readonly TimeSpan FoundFor = TimeSpan.FromMinutes(10);
		public static readonly TimeSpan NothingFor = TimeSpan.FromSeconds(60);
		public static readonly TimeSpan LookupLimit = TimeSpan.FromSeconds(10);
		private const int SweepAt = 256;

		public CompanyAddressPlaceCache(ICompanyAddressLocator locator, TimeProvider clock, ILogger<CompanyAddressPlaceCache> logger)
		{
			mLocator = locator;
			mClock = clock;
			mLogger = logger;
		}

		public async Task<(double Latitude, double Longitude)?> GetAsync(int companyId, CompanyAddress address, CancellationToken cancellationToken)
		{
			if (!address.HasText) return null;
			var key = $"{companyId}|{address.Street}|{address.City}|{address.State}|{address.PostalCode}|{address.Country}";
			var now = mClock.GetUtcNow();
			Entry entry;
			var start = false;
			lock (mLock)
			{
				if (!mEntries.TryGetValue(key, out entry!) || entry.IsExpired(now))
				{
					if (mEntries.Count >= SweepAt)
					{
						foreach (var pair in mEntries.Where(p => p.Value.IsExpired(now)).ToList()) mEntries.Remove(pair.Key);
					}
					entry = new Entry();
					mEntries[key] = entry;
					start = true;
				}
			}
			if (start) _ = RunAsync(entry, companyId, address);
			// A caller that goes away stops waiting; the shared lookup carries on for the others.
			return await entry.Result.Task.WaitAsync(cancellationToken);
		}

		private async Task RunAsync(Entry entry, int companyId, CompanyAddress address)
		{
			(double Latitude, double Longitude)? place = null;
			var ttl = NothingFor;
			try
			{
				using var limit = new CancellationTokenSource(LookupLimit);
				var found = await mLocator.LocateAsync(address, limit.Token);
				// A geocoder that answers a place outside the valid range is treated as having found nothing.
				if (found is { Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 })
				{
					place = found;
					ttl = FoundFor;
				}
				mLogger.LogInformation("Company {CompanyId} has no stored coordinates; the address lookup {Outcome}.", companyId, place == null ? "found nothing" : "found a place");
			}
			catch (Exception ex)
			{
				// The type only: a message could quote the address or the request.
				mLogger.LogWarning("Company {CompanyId} has no stored coordinates; the address lookup failed ({ExceptionType}).", companyId, ex.GetType().Name);
			}
			entry.ExpiresAt = mClock.GetUtcNow() + ttl;
			entry.Result.TrySetResult(place);
		}

		private sealed class Entry
		{
			public TaskCompletionSource<(double Latitude, double Longitude)?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			/// <summary>Null while the lookup runs.</summary>
			public DateTimeOffset? ExpiresAt { get; set; }
			public bool IsExpired(DateTimeOffset now) => ExpiresAt != null && ExpiresAt <= now;
		}

		private readonly ICompanyAddressLocator mLocator;
		private readonly TimeProvider mClock;
		private readonly ILogger<CompanyAddressPlaceCache> mLogger;
		private readonly object mLock = new();
		private readonly Dictionary<string, Entry> mEntries = [];
	}
}
