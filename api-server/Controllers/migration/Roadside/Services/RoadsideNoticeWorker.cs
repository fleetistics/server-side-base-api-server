using exs.Database.Commons.Interfaces;

namespace api_server.Roadside
{
	/// <summary>
	/// Every 15 seconds: plans the emails of the due notices and hands them to <see cref="RoadsideDelivery"/>. Safe with several servers and after a
	/// restart, because a notice is locked while its emails are added. A scope per step; a failure of one notice does not stop the others. Names,
	/// addresses and links are never logged.
	/// </summary>
	public sealed class RoadsideNoticeWorker(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<RoadsideNoticeWorker> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromSeconds(15);
		private const int Batch = 100;

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
				if (stoppingToken.IsCancellationRequested) return;
				List<int> due = [];
				await StepAsync("due notices", async (services, token) =>
					due = await RoadsideNotices.DueAsync(services.GetRequiredService<IRepository>(), time.GetUtcNow().UtcDateTime, Batch, token), stoppingToken);
				foreach (var id in due)
				{
					await StepAsync("a notice", (services, token) => RoadsideNotices.HandleAsync(services.GetRequiredService<IRepository>(), id, time, token), stoppingToken);
				}
				await StepAsync("delivery", (services, token) => services.GetRequiredService<RoadsideDelivery>().RunAsync(token), stoppingToken);
			}
		}

		private async Task StepAsync(string name, Func<IServiceProvider, CancellationToken, Task> step, CancellationToken cancellationToken)
		{
			try
			{
				using var scope = scopeFactory.CreateScope();
				await step(scope.ServiceProvider, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
			catch (Exception ex)
			{
				logger.LogError("Roadside notices: {Step} failed with {Error}", name, ex.GetType().Name);
			}
		}
	}
}
