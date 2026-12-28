using api_server.Inventory;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Sender;

namespace api_server.Notifications
{
	/// <summary>
	/// Every 15 seconds: checks the due event rules, makes the due case reminders and sends the emails. Safe with several servers and after a restart, because
	/// each rule and case is locked and what was done is saved with it. A scope per step; one failure does not stop the others. Nothing personal is logged.
	/// </summary>
	public sealed class NotificationWorker(IServiceScopeFactory scopeFactory, TimeProvider time, ILogger<NotificationWorker> logger) : BackgroundService
	{
		private static readonly TimeSpan RunInterval = TimeSpan.FromSeconds(15);
		private static readonly TimeSpan CheckoutInterval = TimeSpan.FromMinutes(5);
		private DateTimeOffset nextCheckouts;

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				await Task.Delay(RunInterval, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
				if (stoppingToken.IsCancellationRequested) return;

				List<int> rules = [];
				await StepAsync("due rules", async (services, token) => rules = await services.GetRequiredService<NotificationChecks>().DueAsync(token), stoppingToken);
				foreach (var id in rules)
				{
					await StepAsync("a rule", (services, token) => services.GetRequiredService<NotificationChecks>().CheckAsync(id, token), stoppingToken);
				}

				List<WaitingReminder> reminders = [];
				await StepAsync("due reminders", async (services, token) =>
				{
					// While email is off no reminder is made, so none pile up.
					if (services.GetService<EmailOutboxWriter>() == null) return;
					var now = time.GetUtcNow().UtcDateTime;
					reminders = (await CaseReminders.WaitingAsync(services.GetRequiredService<IRepository>(), null, token)).Where(r => r.Due <= now).ToList();
				}, stoppingToken);
				foreach (var reminder in reminders)
				{
					await StepAsync("a reminder",
						(services, token) => CaseReminders.RemindAsync(services.GetRequiredService<IRepository>(), reminder.Id, reminder.CaseId, time, token), stoppingToken);
				}

				if (time.GetUtcNow() >= nextCheckouts)
				{
					nextCheckouts = time.GetUtcNow() + CheckoutInterval;
					List<int> companies = [];
					await StepAsync("check-out companies",
						async (services, token) => companies = await services.GetRequiredService<ICheckoutReminderService>().CompaniesAsync(token), stoppingToken);
					foreach (var companyId in companies)
					{
						await StepAsync("check-out reminders", (services, token) => services.GetRequiredService<ICheckoutReminderService>().RunAsync(companyId, token), stoppingToken);
					}
				}

				await StepAsync("delivery", (services, token) => services.GetRequiredService<NotificationDelivery>().RunAsync(token), stoppingToken);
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
				logger.LogError("Notifications: {Step} failed with {Error}", name, ex.GetType().Name);
			}
		}
	}
}
