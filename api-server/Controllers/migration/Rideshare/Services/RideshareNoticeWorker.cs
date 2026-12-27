namespace api_server.Rideshare
{
	/// <summary>
	/// Every 15 seconds: hands the due reminder emails to <see cref="RideshareDelivery"/>. Safe with several servers and after a restart, because the
	/// reservation and the notice are locked while the email is added.
	/// </summary>
	public sealed class RideshareNoticeWorker(IServiceScopeFactory scopeFactory, ILogger<RideshareNoticeWorker> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromSeconds(15);

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
				if (stoppingToken.IsCancellationRequested) return;
				try
				{
					using var scope = scopeFactory.CreateScope();
					await scope.ServiceProvider.GetRequiredService<RideshareDelivery>().RunAsync(stoppingToken);
				}
				catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
				catch (Exception ex)
				{
					logger.LogError("Rideshare reminders failed with {Error}", ex.GetType().Name);
				}
			}
		}
	}
}
