using System.Security.Cryptography;
using System.Text;

namespace api_server.CompanyMap
{
	/// <summary>
	/// Addresses the lookup did not find, remembered for a day so that they are not asked again on every load. In memory and bounded; only a hash of
	/// the address is kept. One instance for the process.
	/// </summary>
	public sealed class NotFoundAddresses(TimeProvider time)
	{
		private const int Capacity = 10_000;
		private static readonly TimeSpan Kept = TimeSpan.FromHours(24);
		private readonly Dictionary<string, DateTimeOffset> mUntil = [];
		private readonly object mLock = new();

		private static string Key(string? street, string? city, string? state, string? zip) =>
			Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', new[] { street, city, state, zip }.Select(p => (p ?? "").Trim().ToUpperInvariant())))));

		public bool Contains(string? street, string? city, string? state, string? zip)
		{
			var key = Key(street, city, state, zip);
			lock (mLock)
			{
				if (!mUntil.TryGetValue(key, out var until)) return false;
				if (until > time.GetUtcNow()) return true;
				mUntil.Remove(key);
				return false;
			}
		}

		public void Add(string? street, string? city, string? state, string? zip)
		{
			var key = Key(street, city, state, zip);
			var now = time.GetUtcNow();
			lock (mLock)
			{
				if (mUntil.Count >= Capacity && !mUntil.ContainsKey(key))
				{
					foreach (var old in mUntil.Where(p => p.Value <= now).Select(p => p.Key).ToList()) mUntil.Remove(old);
					while (mUntil.Count >= Capacity) mUntil.Remove(mUntil.MinBy(p => p.Value).Key);
				}
				mUntil[key] = now + Kept;
			}
		}
	}
}
