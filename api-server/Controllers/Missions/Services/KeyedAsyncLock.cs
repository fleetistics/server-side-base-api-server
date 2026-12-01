namespace api_server.Missions
{
	/// <summary>
	/// Async mutual exclusion per key: callers with the same key run one at a time, callers with different
	/// keys never wait for each other. A key's semaphore exists only while someone holds or waits for it.
	/// </summary>
	public sealed class KeyedAsyncLock<TKey> where TKey : notnull
	{
		public async Task<IDisposable> LockAsync(TKey key, CancellationToken cancellationToken)
		{
			Entry entry;
			lock (mEntries)
			{
				if (!mEntries.TryGetValue(key, out entry!))
				{
					entry = new Entry();
					mEntries[key] = entry;
				}
				entry.RefCount++;
			}
			try
			{
				await entry.Semaphore.WaitAsync(cancellationToken);
			}
			catch
			{
				release(key, entry, held: false);
				throw;
			}
			return new Releaser(this, key, entry);
		}

		private void release(TKey key, Entry entry, bool held)
		{
			if (held) entry.Semaphore.Release();
			lock (mEntries)
			{
				if (--entry.RefCount == 0) mEntries.Remove(key);
			}
		}

		private sealed class Entry
		{
			public readonly SemaphoreSlim Semaphore = new(1, 1);
			public int RefCount;
		}

		private sealed class Releaser : IDisposable
		{
			public Releaser(KeyedAsyncLock<TKey> owner, TKey key, Entry entry)
			{
				mOwner = owner;
				mKey = key;
				mEntry = entry;
			}

			public void Dispose()
			{
				if (Interlocked.Exchange(ref mDisposed, 1) == 0) mOwner.release(mKey, mEntry, held: true);
			}

			private readonly KeyedAsyncLock<TKey> mOwner;
			private readonly TKey mKey;
			private readonly Entry mEntry;
			private int mDisposed;
		}

		private readonly Dictionary<TKey, Entry> mEntries = new();
	}
}
