using Microsoft.Extensions.Caching.Memory;

namespace api_server.Idempotency
{
	public class IdempotencyStore
	{
		private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

		private readonly IMemoryCache mCache;
		private readonly Dictionary<string, LockEntry> mLocks = new();

		public IdempotencyStore(IMemoryCache cache)
		{
			mCache = cache;
		}

		/// <summary>One semaphore per key plus the number of requests holding or waiting on it. The entry leaves the dictionary only when that number reaches 0.</summary>
		public sealed class LockEntry
		{
			public SemaphoreSlim Semaphore { get; } = new(1, 1);
			internal int Users;
		}

		public bool TryGetResponse(string key, out CachedResponse? response)
		{
			return mCache.TryGetValue(key, out response);
		}

		public void StoreResponse(string key, CachedResponse response)
		{
			mCache.Set(key, response, Ttl);
		}

		/// <summary>Takes a place on the key's entry (it counts as a user until <see cref="ReleaseLock"/>). Pass the same entry back to <see cref="ReleaseLock"/>.</summary>
		public LockEntry GetLock(string key)
		{
			lock (mLocks)
			{
				if (!mLocks.TryGetValue(key, out var entry)) mLocks[key] = entry = new LockEntry();
				entry.Users++;
				return entry;
			}
		}

		/// <summary>Gives the place back. Pass <paramref name="held"/> true after the semaphore was acquired (it is released first), false when the wait was cancelled.</summary>
		public void ReleaseLock(string key, LockEntry entry, bool held)
		{
			if (held) entry.Semaphore.Release();
			lock (mLocks)
			{
				if (--entry.Users == 0) mLocks.Remove(key);
			}
		}
	}
}
