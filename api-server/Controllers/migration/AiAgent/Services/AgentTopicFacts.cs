using System.Globalization;
using db_model.SupportCases;

namespace api_server.AiAgent
{
	public sealed record AgentStockItem(int Id, string Name, string? Vendor, int? OnHand, int? ReorderPoint, long OnOrder, int? MinOrder, decimal UnitCost);
	public sealed record AgentInventory(int Tracked, decimal StockValue, IReadOnlyList<AgentStockItem> Items);

	public sealed record AgentJobGroup(int Count, IReadOnlyList<int> Numbers);
	public sealed record AgentQuote(string Number, decimal Total, string? Company, bool Draft, bool Expired);
	public sealed record AgentJobs(AgentJobGroup Late, AgentJobGroup ToInvoice, AgentJobGroup Unscheduled, AgentJobGroup Action,
		int OpenQuotes, decimal OpenValue, int ExpiredQuotes, IReadOnlyList<AgentQuote> Quotes);

	/// <summary>An open support case: numbers and codes only, never its title or text.</summary>
	public sealed record AgentCase(int Number, short PriorityId, short StatusId, short CategoryId, string? Assignee);

	public sealed record AgentCourse(string Title, int? FirstTryPassRate);
	public sealed record AgentQuestion(string Course, string Prompt, int CorrectPercent, int Answers);
	public sealed record AgentTraining(int People, int FullyTrained, int? PassRate, int? AverageScore, int OpenFeedback,
		IReadOnlyList<AgentCourse> Courses, IReadOnlyList<AgentQuestion> Hardest);

	/// <summary>The four topics over stock, jobs, support cases and training. Pure, like the rest of the calculator.</summary>
	public static partial class AgentFactsCalculator
	{
		private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
		private static string Pct(int? n) => n == null ? "n/a" : N(n.Value) + "%";

		/// <summary>Up to twice the reorder point, less on hand and on order, at least the minimum order; 0 when nothing is needed.</summary>
		public static int SuggestedOrder(AgentStockItem i) =>
			i.OnHand is { } onHand && i.ReorderPoint is { } point && onHand + i.OnOrder <= point
				? (int)Math.Max(Math.Max(1, i.MinOrder ?? 1), 2L * point - onHand - i.OnOrder) : 0;

		public static AgentFacts Inventory(AgentData d)
		{
			var stock = d.Inventory ?? new AgentInventory(0, 0, []);
			if (stock.Tracked == 0)
				return new AgentFacts("There are no stock items yet.", [new("Items tracked", "0")], ["No stock items are tracked."], [new("Add the items you keep in stock, with a reorder point and a cost.", null)]);
			var reorder = stock.Items.Select(i => (Item: i, Order: SuggestedOrder(i))).Where(x => x.Order > 0).ToList();
			var cost = reorder.Sum(x => x.Order * x.Item.UnitCost);
			var unknown = reorder.Count(x => x.Item.UnitCost <= 0);
			var outOf = stock.Items.Where(i => i.OnHand == 0).ToList();
			var over = stock.Items.Where(i => i.ReorderPoint > 0 && i.OnHand > 3L * i.ReorderPoint && i.UnitCost > 0)
				.Select(i => (Item: i, Tied: (i.OnHand!.Value - 2m * i.ReorderPoint!.Value) * i.UnitCost)).OrderByDescending(x => x.Tied).ToList();
			var tied = Math.Round(over.Sum(x => x.Tied));

			var findings = reorder.Take(5).Select(x => $"{x.Item.Name}: {N(x.Item.OnHand!.Value)} on hand, reorder point {N(x.Item.ReorderPoint!.Value)}, order {N(x.Order)}{(x.Item.Vendor == null ? "" : $" from {x.Item.Vendor}")} ({(x.Item.UnitCost > 0 ? Usd(x.Order * x.Item.UnitCost) : "cost unknown")}).").ToList();
			if (reorder.Count == 0) findings.Add("No item is at or below its reorder point once open orders are counted.");
			if (outOf.Count > 0) findings.Add($"Out of stock: {Names(outOf.Select(i => i.Name))}.");
			foreach (var x in over.Take(3)) findings.Add($"{x.Item.Name}: {N(x.Item.OnHand!.Value)} on hand against a reorder point of {N(x.Item.ReorderPoint!.Value)}, about {Usd(Math.Round(x.Tied))} tied up.");

			var actions = new List<AgentAction>();
			if (reorder.Count > 0) actions.Add(new($"Order the {N(reorder.Count)} item{S(reorder.Count, "", "s")} at or below the reorder point.", cost > 0 ? $"{Usd(cost)}{(unknown > 0 ? $", plus {N(unknown)} without a cost" : "")}" : "Fewer stock-outs"));
			if (over.Count > 0) actions.Add(new("Order less of the overstocked items until they fall to twice the reorder point.", $"{Usd(tied)} cash freed"));
			if (actions.Count == 0) actions.Add(new("Nothing to reorder now: keep reorder points and costs up to date.", null));

			return new AgentFacts(
				$"{N(reorder.Count)} item{S(reorder.Count, " should", "s should")} be reordered now{(cost > 0 ? $" ({Usd(cost)})" : "")}. {(over.Count > 0 ? $"{N(over.Count)} item{S(over.Count, " holds", "s hold")} more than three times the reorder point, about {Usd(tied)} of cash tied up." : "No item is badly overstocked.")}",
				[new("Items tracked", N(stock.Tracked)), new("Reorder now", N(reorder.Count)), new("Out of stock", N(outOf.Count)), new("Stock value", Usd(stock.StockValue))],
				findings, actions, tied > 0 ? new AgentSavings(0, tied, "Cash freed from overstock") : null);
		}

		public static AgentFacts Jobs(AgentData d)
		{
			var j = d.Jobs;
			if (j == null) return new AgentFacts("There are no jobs to read.", [], ["No job data."], [new("Create jobs and quotes so they can be followed.", null)]);
			string List(AgentJobGroup g) => g.Numbers.Count == 0 ? "" : $" (job {string.Join(", ", g.Numbers.Take(5).Select(N))}{(g.Count > 5 ? $" and {N(g.Count - 5)} more" : "")})";
			var findings = new List<string>
			{
				$"{N(j.Late.Count)} job{S(j.Late.Count, " is", "s are")} late{List(j.Late)}.",
				$"{N(j.ToInvoice.Count)} completed job{S(j.ToInvoice.Count, " is", "s are")} not invoiced{List(j.ToInvoice)}.",
				$"{N(j.Unscheduled.Count)} job{S(j.Unscheduled.Count, " is", "s are")} not scheduled{List(j.Unscheduled)}.",
				$"{N(j.Action.Count)} job{S(j.Action.Count, " is", "s are")} on hold or need{S(j.Action.Count, "s", "")} a return visit{List(j.Action)}.",
				$"{N(j.OpenQuotes)} quote{S(j.OpenQuotes, " is", "s are")} open, worth {Usd(j.OpenValue)}; {N(j.ExpiredQuotes)} sent quote{S(j.ExpiredQuotes, " has", "s have")} expired.",
			};
			foreach (var q in j.Quotes.Take(3))
				findings.Add($"Quote {q.Number}{(q.Company == null ? "" : $" for {q.Company}")}: {Usd(q.Total)}, {(q.Draft ? "still a draft" : q.Expired ? "expired" : "waiting for an answer")}.");

			var actions = new List<AgentAction>();
			if (j.ToInvoice.Count > 0) actions.Add(new($"Invoice the {N(j.ToInvoice.Count)} completed job{S(j.ToInvoice.Count, "", "s")}.", "Money already earned"));
			if (j.OpenQuotes > 0) actions.Add(new("Follow up the open quotes, the expired ones first.", $"{Usd(j.OpenValue)} in open quotes"));
			if (j.Late.Count > 0) actions.Add(new("Replan or close the late jobs.", "Customers kept informed"));
			if (j.Unscheduled.Count + j.Action.Count > 0) actions.Add(new("Give the unscheduled, on-hold and return-visit jobs a day.", "No job forgotten"));
			if (actions.Count == 0) actions.Add(new("Nothing urgent: no job needs attention and no quote is open.", null));

			return new AgentFacts(
				$"{N(j.Late.Count)} job{S(j.Late.Count, " is", "s are")} late and {N(j.ToInvoice.Count)} wait{S(j.ToInvoice.Count, "s", "")} for an invoice. {N(j.OpenQuotes)} quote{S(j.OpenQuotes, " is", "s are")} open, worth {Usd(j.OpenValue)}.",
				[new("Late jobs", N(j.Late.Count)), new("To invoice", N(j.ToInvoice.Count)), new("Unscheduled", N(j.Unscheduled.Count)), new("Open quotes", Usd(j.OpenValue))],
				findings, actions);
		}

		public static string PriorityName(short id) => id switch { SupportCasePriority.Urgent => "urgent", SupportCasePriority.High => "high", SupportCasePriority.Medium => "medium", _ => "low" };

		public static string CaseStatusName(short id) => id switch
		{
			SupportCaseStatus.Open => "open", SupportCaseStatus.InProgress => "in progress", SupportCaseStatus.Waiting => "waiting", SupportCaseStatus.Resolved => "resolved", _ => "closed",
		};

		public static string CategoryName(short id) => id switch
		{
			SupportCaseCategory.Technical => "Technical", SupportCaseCategory.Billing => "Billing", SupportCaseCategory.FeatureRequest => "Feature request", SupportCaseCategory.Account => "Account",
			SupportCaseCategory.Hardware => "Hardware", SupportCaseCategory.Training => "Training", SupportCaseCategory.Cancellation => "Cancellation", _ => "Other",
		};

		public static AgentFacts Cases(AgentData d)
		{
			var open = d.Cases ?? [];
			var pressing = open.Where(c => c.PriorityId >= SupportCasePriority.High).OrderByDescending(c => c.PriorityId).ThenBy(c => c.Number).ToList();
			var waiting = open.Count(c => c.StatusId == SupportCaseStatus.Waiting);
			var categories = open.GroupBy(c => c.CategoryId).Select(g => (Name: CategoryName(g.Key), Count: g.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Name).ToList();
			var holder = open.Where(c => c.Assignee != null).GroupBy(c => c.Assignee!).Select(g => (Name: g.Key, Count: g.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Name).FirstOrDefault();
			var unassigned = open.Count(c => c.Assignee == null);

			var findings = new List<string> { $"{N(open.Count)} case{S(open.Count, " is", "s are")} open, {N(waiting)} of them waiting; {N(unassigned)} {S(unassigned, "has", "have")} no assignee." };
			foreach (var c in pressing.Take(5)) findings.Add($"Case {N(c.Number)}: {PriorityName(c.PriorityId)}, {CaseStatusName(c.StatusId)}, {(c.Assignee == null ? "unassigned" : $"assigned to {c.Assignee}")}.");
			if (categories.Count > 0) findings.Add($"Most common categories: {string.Join(", ", categories.Take(3).Select(x => $"{x.Name} ({N(x.Count)})"))}.");
			if (holder.Name != null) findings.Add($"{holder.Name} holds the most open cases ({N(holder.Count)}).");

			var actions = new List<AgentAction>();
			if (pressing.Count > 0) actions.Add(new($"Work the urgent and high cases first ({string.Join(", ", pressing.Take(3).Select(c => N(c.Number)))}).", "Fewer escalations"));
			if (waiting > 0) actions.Add(new("Check what the waiting cases are waiting for.", "Cases closed sooner"));
			if (unassigned > 0) actions.Add(new($"Assign the {N(unassigned)} case{S(unassigned, "", "s")} without an owner.", "Clear responsibility"));
			if (actions.Count == 0) actions.Add(new("Nothing urgent in the support queue.", null));

			return new AgentFacts(
				$"{N(open.Count)} support case{S(open.Count, " is", "s are")} open, {N(pressing.Count)} urgent or high. {N(waiting)} {S(waiting, "is", "are")} waiting.",
				[new("Open cases", N(open.Count)), new("Urgent or high", N(pressing.Count)), new("Waiting", N(waiting)), new("Unassigned", N(unassigned))],
				findings, actions);
		}

		public static AgentFacts Training(AgentData d)
		{
			var t = d.Training;
			if (t == null) return new AgentFacts("The training dashboard could not be read.", [], ["No training data."], [new("Open the training dashboard.", null)]);
			var weakest = t.Courses.Where(c => c.FirstTryPassRate != null).OrderBy(c => c.FirstTryPassRate).ThenBy(c => c.Title).Take(3).ToList();
			var findings = new List<string> { $"{N(t.FullyTrained)} of {N(t.People)} people are fully trained; in the last 90 days the pass rate was {Pct(t.PassRate)} and the average score {Pct(t.AverageScore)}." };
			if (weakest.Count > 0) findings.Add($"Lowest first-try pass rate: {string.Join(", ", weakest.Select(c => $"{c.Title} ({Pct(c.FirstTryPassRate)})"))}.");
			foreach (var q in t.Hardest.Take(3)) findings.Add($"Hard question in {q.Course} ({N(q.CorrectPercent)}% correct of {N(q.Answers)}): {q.Prompt}");
			findings.Add($"{N(t.OpenFeedback)} course feedback item{S(t.OpenFeedback, " is", "s are")} open.");

			var missing = Math.Max(0, t.People - t.FullyTrained);
			var actions = new List<AgentAction>();
			if (missing > 0) actions.Add(new($"Remind the {N(missing)} {S(missing, "person", "people")} who still {S(missing, "has", "have")} courses to finish.", "A trained team"));
			if (weakest.Count > 0) actions.Add(new($"Review the course {weakest[0].Title} where first tries fail most.", "Higher pass rate"));
			if (t.OpenFeedback > 0) actions.Add(new("Answer the open course feedback.", "Better courses"));
			if (actions.Count == 0) actions.Add(new("Nothing urgent in training.", null));

			return new AgentFacts(
				$"{N(t.FullyTrained)} of {N(t.People)} people are fully trained, with a {Pct(t.PassRate)} pass rate in the last 90 days.",
				[new("People", N(t.People)), new("Fully trained", N(t.FullyTrained)), new("Pass rate", Pct(t.PassRate)), new("Average score", Pct(t.AverageScore))],
				findings, actions);
		}
	}
}
