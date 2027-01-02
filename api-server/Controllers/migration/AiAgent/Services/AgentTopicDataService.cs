using api_server.CompanySettings;
using api_server.Home;
using api_server.Inventory;
using api_server.Jobs;
using api_server.Training;
using db_model.AiAssistance;
using db_model.Inventory;
using db_model.SupportCases;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.AiAgent
{
	public interface IAgentTopicDataService
	{
		/// <summary>Adds the data of the asked topics (stock, jobs, support cases, training) for one company; the other topics are left unread.</summary>
		Task<AgentData> AddAsync(AgentData data, int userId, int companyId, IReadOnlyCollection<short> topics, CancellationToken cancellationToken);
	}

	/// <summary>Reads through the readers of each area. No free text written by users is taken, except the names of stock items, courses and course questions.</summary>
	public sealed class AgentTopicDataService(IRepository repository, IStockService stock, IJobQuoteService quotes, ITrainingDashboardService training,
		ICompanySettingsService settings, TimeProvider time) : IAgentTopicDataService
	{
		public async Task<AgentData> AddAsync(AgentData data, int userId, int companyId, IReadOnlyCollection<short> topics, CancellationToken cancellationToken)
		{
			if (topics.Contains(AiAgentTopic.Inventory)) data = data with { Inventory = await InventoryAsync(companyId, userId, cancellationToken) };
			if (topics.Contains(AiAgentTopic.Jobs)) data = data with { Jobs = await JobsAsync(companyId, cancellationToken) };
			if (topics.Contains(AiAgentTopic.Cases)) data = data with { Cases = await CasesAsync(companyId, cancellationToken) };
			if (topics.Contains(AiAgentTopic.Training)) data = data with { Training = await TrainingAsync(userId, companyId, cancellationToken) };
			return data;
		}

		private async Task<AgentInventory> InventoryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var summary = await stock.SummaryAsync(companyId, userId, cancellationToken);
			var current = await stock.CurrentAsync(companyId, userId, cancellationToken);
			// The reorder rows carry the units on order and the vendor; the list rows have no reorder point.
			var attention = (await stock.ReorderAsync(companyId, userId, cancellationToken)).ToDictionary(r => r.Id);
			var points = await repository.GetQueryable<StockItem>(i => i.CompanyId == companyId && i.ArchivedDate == null).AsNoTracking()
				.Select(i => new { i.Id, i.ReorderPoint, i.MinOrder }).ToDictionaryAsync(i => i.Id, cancellationToken);
			return new AgentInventory(summary.Items, summary.InventoryValue, current.Select(r =>
			{
				attention.TryGetValue(r.Id, out var need);
				points.TryGetValue(r.Id, out var point);
				return new AgentStockItem(r.Id, Name(r.Name, "a stock item"), need?.Vendor is { } vendor ? Name(vendor, "a supplier") : null,
					r.Quantity, point?.ReorderPoint, need?.OnOrder ?? 0, point?.MinOrder, r.UnitCost);
			}).ToList());
		}

		private async Task<AgentJobs> JobsAsync(int companyId, CancellationToken cancellationToken)
		{
			var days = await HomeDays.ReadAsync(settings, time, companyId, cancellationToken);
			var rows = JobAttention.Rows(repository, companyId, days.Today);
			async Task<AgentJobGroup> Group(string group)
			{
				var of = JobAttention.Of(rows, group);
				return new AgentJobGroup(await of.CountAsync(cancellationToken), await of.OrderBy(r => r.Job.Number).Select(r => r.Job.Number).Take(10).ToListAsync(cancellationToken));
			}
			var summary = await quotes.SummaryAsync(companyId, cancellationToken);
			var first = await quotes.FirstAsync(companyId, 10, cancellationToken);
			return new AgentJobs(await Group(JobAttention.Late), await Group(JobAttention.Invoice), await Group(JobAttention.Unscheduled), await Group(JobAttention.Action),
				summary.Draft + summary.Sent, summary.OpenValue, summary.ExpiredSent,
				first.Select(q => new AgentQuote(q.Number, q.Total, string.IsNullOrWhiteSpace(q.CompanyName) || q.CompanyName.Contains('@') ? null : q.CompanyName.Trim(),
					q.StatusId == 1, q.IsExpired)).ToList());
		}

		private async Task<IReadOnlyList<AgentCase>> CasesAsync(int companyId, CancellationToken cancellationToken)
		{
			var users = repository.GetQueryable<User>().AsNoTracking();
			var rows = await repository.GetQueryable<SupportCase>(c => c.CompanyId == companyId && c.StatusId != SupportCaseStatus.Resolved && c.StatusId != SupportCaseStatus.Closed).AsNoTracking()
				.Select(c => new
				{
					c.Number, c.PriorityId, c.StatusId, c.CategoryId,
					Assignee = users.Where(u => u.Id == c.AssignedToUserId).Select(u => u.DisplayName).FirstOrDefault(),
				}).ToListAsync(cancellationToken);
			return rows.Select(r => new AgentCase(r.Number, r.PriorityId, r.StatusId, r.CategoryId, r.Assignee == null ? null : Name(r.Assignee, "a team member"))).ToList();
		}

		private async Task<AgentTraining?> TrainingAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			// The dashboard refuses anyone who is not a training administrator.
			var found = await training.DashboardAsync(userId, companyId, new TrainingDashboardQuery(), cancellationToken);
			if (found.Value is not { } d) return null;
			return new AgentTraining(d.Kpis.TotalPeopleCount, d.Kpis.FullyTrainedCount, d.Kpis.PassRate, d.Kpis.AvgScore, d.Kpis.OpenFeedbackCount,
				d.PerCourse.Select(c => new AgentCourse(Name(c.Title, "a course"), c.FirstTryPassRate)).ToList(),
				d.Hardest.Take(5).Select(q => new AgentQuestion(Name(q.CourseTitle, "a course"), Name(q.Prompt, "a course question"), 100 - q.WrongRate, q.Answers)).ToList());
		}

		/// <summary>A name that holds an address is not used.</summary>
		private static string Name(string value, string otherwise) => string.IsNullOrWhiteSpace(value) || value.Contains('@') ? otherwise : value.Trim();
	}
}
