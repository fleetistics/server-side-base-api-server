using System.Globalization;
using db_model.Assets;
using db_model.CustomerNotices;
using db_model.FleetManagement;
using db_model.Notifications;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Notifications
{
	/// <summary>What of an order a change of which is told.</summary>
	internal sealed record OrderSnapshot(int AssetId, int? AssigneeUserId, string Title, short StatusId, short PriorityId, DateOnly? DueDate, DateOnly? PlannedDate,
		TimeOnly? PlannedTime)
	{
		public static OrderSnapshot Of(FleetWorkOrder o) =>
			new(o.CompanyAssetId, o.AssigneeUserId, o.Title, o.StatusId, o.PriorityId, o.DueDate, o.ScheduledDate, o.ScheduledTime);
	}

	/// <summary>
	/// The event "maintenance order assigned or changed". Called inside the order's own transaction, after the order is saved, so the notice exists exactly
	/// when the change does. It goes to the person assigned after the change; nobody is told about their own change.
	/// </summary>
	internal static class OrderNotices
	{
		private static readonly string[] Statuses = ["Draft", "Approved", "In Progress", "On Hold", "Completed", "Archived"];
		private static readonly string[] Priorities = ["Low", "Medium", "High", "Critical"];
		private const string Page = "/fleet-management/work-orders";

		public static async Task CreatedAsync(IRepository repository, FleetWorkOrder order, int userId, DateTime now, CancellationToken cancellationToken)
		{
			if (order.AssigneeUserId is not { } assignee || assignee == userId) return;
			if (await NoticeWriter.RuleAsync(repository, order.CompanyId, NotificationEvent.Order, cancellationToken) is not { } rule) return;
			await AssignedAsync(repository, rule, order, assignee, now, cancellationToken);
		}

		public static async Task ChangedAsync(IRepository repository, OrderSnapshot before, FleetWorkOrder order, int userId, DateTime now, CancellationToken cancellationToken)
		{
			if (order.AssigneeUserId is not { } assignee || assignee == userId) return;
			var after = OrderSnapshot.Of(order);
			if (before == after) return;
			if (await NoticeWriter.RuleAsync(repository, order.CompanyId, NotificationEvent.Order, cancellationToken) is not { } rule) return;
			if (before.AssigneeUserId != assignee)
			{
				await AssignedAsync(repository, rule, order, assignee, now, cancellationToken);
				return;
			}
			var asset = await AssetAsync(repository, order.CompanyAssetId, cancellationToken);
			var lines = new List<string> { $"**WO-{order.Number}** {NoticeWriter.Value(order.Title)} ({NoticeWriter.Value(asset)})" };
			if (before.AssetId != after.AssetId) lines.Add($"Asset: {NoticeWriter.Value(asset)}");
			if (before.Title != after.Title) lines.Add($"Title: {NoticeWriter.Value(after.Title)}");
			if (before.StatusId != after.StatusId) lines.Add($"Status: {Statuses[after.StatusId - 1]}");
			if (before.PriorityId != after.PriorityId) lines.Add($"Priority: {Priorities[after.PriorityId - 1]}");
			if (before.DueDate != after.DueDate) lines.Add($"Due date: {Day(after.DueDate)}");
			if (before.PlannedDate != after.PlannedDate) lines.Add($"Planned date: {Day(after.PlannedDate)}");
			if (before.PlannedTime != after.PlannedTime) lines.Add($"Planned time: {after.PlannedTime?.ToString("h:mm tt", CultureInfo.InvariantCulture) ?? "none"}");
			await SendAsync(repository, rule, $"Maintenance order WO-{order.Number} was changed", lines, lines.Count, $"{Page}?open={order.Id}", assignee, now, cancellationToken);
		}

		/// <summary>One notice per assigned person, with the number of orders.</summary>
		public static async Task ImportedAsync(IRepository repository, int companyId, IReadOnlyList<FleetWorkOrder> orders, int userId, DateTime now,
			CancellationToken cancellationToken)
		{
			var people = orders.Where(o => o.AssigneeUserId is { } a && a != userId).GroupBy(o => o.AssigneeUserId!.Value).ToList();
			if (people.Count == 0) return;
			if (await NoticeWriter.RuleAsync(repository, companyId, NotificationEvent.Order, cancellationToken) is not { } rule) return;
			foreach (var group in people)
			{
				var count = group.Count();
				var lines = group.OrderBy(o => o.Number).Take(NoticeWriter.Lines).Select(o => $"**WO-{o.Number}** {NoticeWriter.Value(o.Title)}").ToList();
				var title = count == 1 ? "A maintenance order was assigned to you" : $"{count} maintenance orders were assigned to you";
				await SendAsync(repository, rule, title, lines, count, Page, group.Key, now, cancellationToken);
			}
		}

		private static async Task AssignedAsync(IRepository repository, NotificationRule rule, FleetWorkOrder order, int assignee, DateTime now, CancellationToken cancellationToken)
		{
			var asset = await AssetAsync(repository, order.CompanyAssetId, cancellationToken);
			var lines = new List<string> { $"**WO-{order.Number}** {NoticeWriter.Value(order.Title)} ({NoticeWriter.Value(asset)})", $"Priority: {Priorities[order.PriorityId - 1]}" };
			if (order.DueDate != null) lines.Add($"Due date: {Day(order.DueDate)}");
			await SendAsync(repository, rule, $"Maintenance order WO-{order.Number} was assigned to you", lines, lines.Count, $"{Page}?open={order.Id}", assignee, now, cancellationToken);
		}

		private static async Task SendAsync(IRepository repository, NotificationRule rule, string title, List<string> lines, int total, string target, int assignee, DateTime now,
			CancellationToken cancellationToken)
		{
			var people = await NoticeWriter.PeopleAsync(repository, rule.CompanyId, [assignee], cancellationToken);
			await NoticeWriter.AddAsync(repository, rule, title, NoticeWriter.Body(lines, total, "Open maintenance orders", target), NoticeSeverity.Info, people, now,
				cancellationToken);
		}

		private static Task<string?> AssetAsync(IRepository repository, int assetId, CancellationToken cancellationToken) =>
			repository.GetQueryable<CompanyAsset>(a => a.Id == assetId).AsNoTracking().Select(a => (string?)a.AssetCode).SingleOrDefaultAsync(cancellationToken);

		private static string Day(DateOnly? day) => day?.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) ?? "none";
	}
}
