using db_model.Companies;
using db_model.DemoAccounts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.DemoAccounts
{
	/// <summary>
	/// Ends the demos whose last day is over, repeats what an ended demo still needs, and gives up demos whose creation stopped. A scope per run and per demo;
	/// a failure is logged without names and tried again, and one demo does not stop the others.
	/// </summary>
	public sealed class DemoEndWorker(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<DemoEndWorker> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromMinutes(5);
		private static readonly TimeSpan CreatingLimit = TimeSpan.FromMinutes(30);

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
				if (stoppingToken.IsCancellationRequested) return;
				try
				{
					await RunAsync(stoppingToken);
				}
				catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
				{
					return;
				}
				catch (Exception ex)
				{
					logger.LogError("Demo accounts: a run failed with {Error}", ex.GetType().Name);
				}
			}
		}

		private async Task RunAsync(CancellationToken cancellationToken)
		{
			List<int> due, unfinished, stopped;
			using (var scope = scopeFactory.CreateScope())
			{
				var repository = scope.ServiceProvider.GetRequiredService<IRepository>();
				var now = time.GetUtcNow().UtcDateTime;

				// No time zone is more than a day ahead of UTC; the exact day is checked for each demo under its lock.
				var latest = DateOnly.FromDateTime(now).AddDays(1);
				due = await repository.GetQueryable<DemoAccount>(d => d.StateId == DemoState.Ready && d.LastDay < latest).Select(d => d.Id).ToListAsync(cancellationToken);

				var ended = repository.GetQueryable<DemoAccount>(d => d.StateId == DemoState.Ended);
				var members = repository.GetQueryable<User2Company>(m => m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany);
				var users = repository.GetQueryable<User>();
				var sessions = repository.GetQueryable<UserSession>(s => s.StatusId == UserSessionStatus.Active && s.SessionKey != null && s.SessionKey != "");
				unfinished = await ended.Where(d => members.Any(m => m.CompanyId == d.CompanyId) || users.Any(u => u.CompanyId == d.CompanyId)
					|| sessions.Any(s => s.CompanyId == d.CompanyId)).Select(d => d.Id).ToListAsync(cancellationToken);

				var oldest = now - CreatingLimit;
				stopped = await repository.GetQueryable<DemoAccount>(d => d.StateId == DemoState.Creating && d.CreationDate < oldest).Select(d => d.Id).ToListAsync(cancellationToken);
			}

			foreach (var id in due) await OneAsync(id, lifecycle => lifecycle.EndAsync(id, null, null, cancellationToken), cancellationToken);
			foreach (var id in unfinished) await OneAsync(id, lifecycle => lifecycle.RepeatEndAsync(id, cancellationToken), cancellationToken);
			foreach (var id in stopped) await OneAsync(id, lifecycle => lifecycle.FailAsync(id, null, cancellationToken), cancellationToken);
		}

		private async Task OneAsync(int demoId, Func<DemoLifecycle, Task> work, CancellationToken cancellationToken)
		{
			try
			{
				using var scope = scopeFactory.CreateScope();
				await work(scope.ServiceProvider.GetRequiredService<DemoLifecycle>());
			}
			catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
			{
				logger.LogError("Demo {DemoId}: the worker failed with {Error}", demoId, ex.GetType().Name);
			}
		}
	}
}
