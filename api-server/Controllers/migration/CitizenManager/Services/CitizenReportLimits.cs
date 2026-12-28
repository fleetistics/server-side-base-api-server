using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace api_server.CitizenManager
{
	/// <summary>
	/// The limits of the public report form, all in memory, with the numbers of <c>RateLimiting:CitizenReport</c>. Opening and sending per address are
	/// named policies of the rate limiter; the rest is asked here.
	/// </summary>
	public sealed class CitizenReportLimits : IDisposable
	{
		public const string OpenPolicy = "citizen-report-open";
		public const string SendPolicy = "citizen-report-send";
		private const string Section = "RateLimiting:CitizenReport:";
		/// <summary>The bucket of the visitors whose address is not visible.</summary>
		private const string Shared = "shared";

		public CitizenReportLimits(IConfiguration configuration)
		{
			int Number(string key, int fallback) => Math.Max(1, configuration.GetValue(Section + key, fallback));
			var perForm = Number("FormPerHour", 300);
			var receipts = Number("ReceiptsPerDay", 3);
			var perAddress = Number("ReceivingPerAddress", 2);
			mForm = PartitionedRateLimiter.Create<int, int>(id => RateLimitPartition.GetFixedWindowLimiter(id, _ => Window(perForm, TimeSpan.FromHours(1))));
			mReceipts = PartitionedRateLimiter.Create<string, string>(email => RateLimitPartition.GetFixedWindowLimiter(email, _ => Window(receipts, TimeSpan.FromDays(1))));
			mReceiving = new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = Number("ReceivingAtOnce", 8), QueueLimit = 0 });
			// The shared bucket has no limit of its own besides the server's.
			mReceivingByAddress = PartitionedRateLimiter.Create<string, string>(address => address == Shared
				? RateLimitPartition.GetNoLimiter(address)
				: RateLimitPartition.GetConcurrencyLimiter(address, _ => new ConcurrencyLimiterOptions { PermitLimit = perAddress, QueueLimit = 0 }));
		}

		private static FixedWindowRateLimiterOptions Window(int permits, TimeSpan window) => new() { PermitLimit = permits, Window = window, QueueLimit = 0 };

		/// <summary>The visitor's address as a partition key (IPv6 by its /64); null when it is not visible.</summary>
		private static string? AddressOf(HttpContext context)
		{
			var address = context.Connection.RemoteIpAddress;
			// A forwarded address the middleware did not take means the connection's address is a proxy's.
			var untrusted = context.Request.Headers.ContainsKey("X-Forwarded-For") && !context.Request.Headers.ContainsKey("X-Original-For");
			if (address == null || untrusted) return null;
			if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
			if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
			var bytes = address.GetAddressBytes();
			Array.Clear(bytes, 8, 8);
			return new IPAddress(bytes) + "/64";
		}

		internal static void AddPolicies(RateLimiterOptions options)
		{
			void Add(string name, string key, int limit, string sharedKey, int sharedLimit, TimeSpan window) =>
				options.AddPolicy(name, context =>
				{
					var address = AddressOf(context);
					var configuration = context.RequestServices.GetRequiredService<IConfiguration>();
					var permits = Math.Max(1, address == null ? configuration.GetValue(Section + sharedKey, sharedLimit) : configuration.GetValue(Section + key, limit));
					return RateLimitPartition.GetFixedWindowLimiter(address ?? Shared, _ => Window(permits, window));
				});
			Add(OpenPolicy, "OpenPerMinute", 60, "SharedOpenPerMinute", 1200, TimeSpan.FromMinutes(1));
			Add(SendPolicy, "SendPerTenMinutes", 10, "SharedSendPerTenMinutes", 300, TimeSpan.FromMinutes(10));
		}

		public bool TryCountForForm(int formId)
		{
			using var lease = mForm.AttemptAcquire(formId);
			return lease.IsAcquired;
		}

		public bool TryCountReceipt(string email)
		{
			using var lease = mReceipts.AttemptAcquire(email.Trim().ToLowerInvariant());
			return lease.IsAcquired;
		}

		/// <summary>A place among the reports being received, to dispose when done; null when there is none.</summary>
		public IDisposable? TryReceive(HttpContext context)
		{
			var mine = mReceivingByAddress.AttemptAcquire(AddressOf(context) ?? Shared);
			if (mine.IsAcquired)
			{
				var all = mReceiving.AttemptAcquire();
				if (all.IsAcquired) return new Places(mine, all);
				all.Dispose();
			}
			mine.Dispose();
			return null;
		}

		private sealed class Places(RateLimitLease first, RateLimitLease second) : IDisposable
		{
			public void Dispose()
			{
				first.Dispose();
				second.Dispose();
			}
		}

		public void Dispose()
		{
			mForm.Dispose();
			mReceipts.Dispose();
			mReceiving.Dispose();
			mReceivingByAddress.Dispose();
		}

		private readonly PartitionedRateLimiter<int> mForm;
		private readonly PartitionedRateLimiter<string> mReceipts;
		private readonly ConcurrencyLimiter mReceiving;
		private readonly PartitionedRateLimiter<string> mReceivingByAddress;
	}
}

// Here, so that DiHelper needs one line and no using.
namespace Microsoft.Extensions.DependencyInjection
{
	public static class CitizenReportRateLimits
	{
		public static IServiceCollection AddCitizenReportRateLimits(this IServiceCollection services) =>
			services.AddSingleton<api_server.CitizenManager.CitizenReportLimits>().Configure<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>(api_server.CitizenManager.CitizenReportLimits.AddPolicies);
	}
}
