using db_model.AiAssistance;

namespace api_server.AiAgent
{
	/// <summary>
	/// A skill: a skill.md the model follows, trigger words that route a typed question to it, and the topic whose calculation supplies the numbers.
	/// <paramref name="Available"/> is false when the caller may not use the skill (Training without training administration): it can be read but not used or edited.
	/// </summary>
	public sealed record AgentSkill(string Key, string Name, string Icon, short TopicId, IReadOnlyList<string> Triggers, IReadOnlyList<string> Sources, string SkillMd, bool BuiltIn, bool Edited, bool Available);

	/// <summary>The built-in skills, routing and the preset questions (port of the handoff's skills.ts; steps and sources rewritten for the data new-gen really has).</summary>
	public static class AgentSkills
	{
		public const string SavingsKey = "savings-finder";
		public const int MaxSkillMdLength = AiAgentLimits.SkillMd;

		/// <summary>Topics whose calculation exists; all the built-in ones today.</summary>
		public static bool HasData(short topicId) => topicId is AiAgentTopic.Savings or AiAgentTopic.Fleet or AiAgentTopic.Employees
			or AiAgentTopic.Inventory or AiAgentTopic.Jobs or AiAgentTopic.Cases or AiAgentTopic.Training;

		/// <summary>The topics a custom skill may use. Training is left out: its answers are for training administrators only, by the built-in skill.</summary>
		public static bool CustomTopic(short topicId) => HasData(topicId) && topicId != AiAgentTopic.Training;

		public const string TrainingKey = "training-coach";

		private static string Md(string name, string description, string data, string[] whenToUse, string[] steps) =>
			$"---\nname: {name}\ndescription: {description}\ndata: {data}\n---\n\n# {name}\n\n## When to use\n{string.Join("\n", whenToUse.Select(x => "- " + x))}\n\n## Steps\n{string.Join("\n", steps.Select((x, i) => $"{i + 1}. {x}"))}\n\n## Output\n{string.Join("\n", Output.Select(x => "- " + x))}\n";

		private static readonly string[] Output =
		[
			"Summary: two sentences, lead with the money or the risk.",
			"Four key numbers.",
			"Findings: one line each, name the vehicle / item / person.",
			"Recommended actions: each with its estimated impact ($/mo, one-time cash, or the outcome).",
		];

		public static readonly IReadOnlyList<AgentSkill> BuiltIn =
		[
			new(SavingsKey, "Savings finder", "DollarSign", AiAgentTopic.Savings,
				["save", "saving", "savings", "cost", "costs", "cut", "money", "spend", "waste", "cheaper", "budget", "profit", "margin", "overview", "business"],
				["Fleet & fuel", "Employees", "Inventory", "Jobs & revenue"],
				Md("savings-finder", "Find the biggest savings and growth opportunities across the whole account.", "vehicles, fuel, the team, stock, jobs and quotes",
					["The question is about saving money, cutting costs, profit or \"where should we focus\".", "No other skill matches clearly."],
					["Run the fleet, team, inventory and jobs topics.", "Collect each one's monthly savings and one-time cash.", "Rank the opportunities by yearly value (monthly x 12 + one-time).", "Show the value of open quotes separately as growth; never add it to the savings.", "Recommend the first action of the top ones."]),
				true, false, true),
			new("fleet-savings", "Fleet & fuel", "Truck", AiAgentTopic.Fleet,
				["fleet", "vehicle", "vehicles", "truck", "trucks", "van", "fuel", "gas", "diesel", "idle", "idling", "engine", "battery", "mileage", "driver", "drivers", "offline"],
				["Vehicle fuel and idle readings", "Map state and warnings"],
				Md("fleet-savings", "Find idling and fuel savings and the vehicles that need attention first.", "device fuel, idle fuel and distance readings; map activity, warnings and last report",
					["Questions about vehicles, fuel, idling, engine warnings or devices that stopped reporting."],
					["Add up the fuel used and the idle fuel used by the vehicles over the last 30 days; idle cost = idle fuel x the company's fuel price.", "Name the vehicles that idled the most.", "List vehicles with the engine fault warning, a low battery, or no report for more than a day.", "Say how many vehicles have no fuel readings, so the totals are understood as partial."]),
				true, false, true),
			new("workforce-productivity", "Employees", "Users", AiAgentTopic.Employees,
				["employee", "employees", "staff", "team", "user", "users", "member", "members", "join", "access", "login", "hire", "suspended"],
				["Team members", "Join requests", "Sign-ins"],
				Md("workforce-productivity", "Show who is on the team, who is waiting to join and who has stopped signing in.", "company members, join requests and latest sign-ins",
					["Questions about the team, users, access, join requests or who is active."],
					["Count active and suspended members.", "Count join requests waiting for an answer.", "List active members who have not signed in for 30 days.", "Mention people who joined recently."]),
				true, false, true),
			new("inventory-optimizer", "Inventory", "Package", AiAgentTopic.Inventory,
				["inventory", "stock", "reorder", "order", "parts", "part", "supplies", "warehouse", "overstock", "purchase", "po", "cash"],
				["Stock items", "Reorder points", "Open vendor orders"],
				Md("inventory-optimizer", "Say what to reorder now and where cash is tied up in stock.", "stock items with on hand, reorder point, units on order, minimum order, cost and supplier",
					["Questions about stock, reordering, purchasing or cash tied up in inventory."],
					["List items whose on hand plus on order is at or below the reorder point. Suggested order = up to 2x the reorder point, less on hand and on order, at least the minimum order; a cost of 0 is unknown.", "List items out of stock.", "Find items above 3x the reorder point; cash tied = (on hand - 2x reorder point) x cost."]),
				true, false, true),
			new("jobs-revenue", "Jobs & revenue", "ClipboardList", AiAgentTopic.Jobs,
				["job", "jobs", "visit", "visits", "late", "schedule", "quote", "quotes", "revenue", "sales", "grow", "growth", "customer", "customers", "invoice", "dispatch"],
				["Jobs", "Job quotes"],
				Md("jobs-revenue", "Find the jobs that need action and the revenue waiting in open quotes.", "jobs and job quotes",
					["Questions about jobs, visits, quotes, invoices, revenue or growth."],
					["Count late jobs and completed jobs not yet invoiced.", "Count unscheduled jobs and jobs on hold or needing a return visit.", "List open quotes with their value, and the expired ones; recommend follow-up."]),
				true, false, true),
			new("support-triage", "Support cases", "Headset", AiAgentTopic.Cases,
				["support", "case", "cases", "ticket", "tickets", "complaint", "complaints", "issue", "issues", "help", "queue", "urgent"],
				["Support cases"],
				Md("support-triage", "Say which support cases need action and what keeps coming up.", "support cases with status, priority, category and assignee",
					["Questions about support cases, tickets or customer issues."],
					["Count open cases; list urgent and high priority ones with number, status and assignee.", "Rank categories by count.", "Find the person holding the most open cases.", "Count waiting cases."]),
				true, false, true),
			new("training-coach", "Training", "GraduationCap", AiAgentTopic.Training,
				["training", "train", "course", "courses", "learn", "learning", "onboarding", "quiz", "certification", "compliance"],
				["Training dashboard"],
				Md("training-coach", "Show who still needs training and where learners struggle.", "training dashboard: people, pass rates, hardest questions",
					["Questions about training, courses or onboarding."],
					["People fully trained vs counted.", "Courses with the lowest first-try pass rate.", "The hardest questions (lowest % correct).", "Open course feedback."]),
				true, false, true),
		];

		/// <summary>Template for a new custom skill.</summary>
		public const string NewSkillTemplate = "---\nname: my-skill\ndescription: What this skill finds.\ndata: which portal data it reads\n---\n\n# my-skill\n\n## When to use\n- \n\n## Steps\n1. \n\n## Output\n- Summary, four key numbers, findings, recommended actions with impact.\n";

		/// <summary>The one-click questions; each runs the built-in skill of its topic. Training is offered to training administrators only.</summary>
		public static readonly IReadOnlyList<(short TopicId, string Label, string Icon, string Prompt)> DefaultQueries =
		[
			(AiAgentTopic.Fleet, "Fleet", "Truck", "Where is my fleet wasting money, and which vehicles need attention first?"),
			(AiAgentTopic.Employees, "Employees", "Users", "Who is on my team, who is waiting to join, and who has stopped signing in?"),
			(AiAgentTopic.Inventory, "Inventory", "Package", "What should I reorder now, and where is cash tied up in stock?"),
			(AiAgentTopic.Jobs, "Jobs", "ClipboardList", "Which jobs need action, and where is revenue waiting?"),
			(AiAgentTopic.Cases, "Support Cases", "Headset", "Which support cases need action, and what keeps coming up?"),
			(AiAgentTopic.Training, "Training", "GraduationCap", "Who still needs training, and which courses are people struggling with?"),
		];

		/// <summary>Chips under the prompt box (only questions the available skills can answer).</summary>
		public static readonly IReadOnlyList<string> SavingsPrompts =
		[
			"Find savings across my whole business",
			"How can I cut fuel and idling costs?",
			"Which vehicles idle the most?",
			"Which vehicles need attention first?",
			"What should I reorder now?",
			"Which jobs need action?",
			"Who is waiting to join my team?",
			"Who has stopped signing in?",
		];

		public static IReadOnlyList<string> Followups(short topicId) => topicId switch
		{
			AiAgentTopic.Fleet => ["Which vehicles idle the most?", "Which vehicles stopped reporting?"],
			AiAgentTopic.Employees => ["Who has stopped signing in?", "Who is waiting to join my team?"],
			AiAgentTopic.Inventory => ["Which items are out of stock?", "Where is cash tied up in stock?"],
			AiAgentTopic.Jobs => ["Which jobs are not invoiced yet?", "Which quotes have expired?"],
			AiAgentTopic.Cases => ["Which urgent support cases are open?", "What support issues keep coming up?"],
			AiAgentTopic.Training => ["Which courses are people struggling with?", "How many people are fully trained?"],
			_ => ["How can I cut fuel and idling costs?", "Who has stopped signing in?"],
		};

		private static string words(string text)
		{
			var chars = text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c) ? c : ' ').ToArray();
			return " " + string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
		}

		/// <summary>
		/// Picks the skills for a typed question: each trigger found as a whole word scores 1, a multi-word trigger 2. A specific topic beats the general
		/// Savings finder; the best skill and any within one point of it are kept (at most 2). No trigger found: the Savings finder. Only skills with data take part.
		/// </summary>
		public static IReadOnlyList<AgentSkill> Route(string question, IReadOnlyList<AgentSkill> skills)
		{
			var text = words(question);
			var usable = skills.Where(s => s.Available).ToList();
			var scored = usable
				.Select(s => (Skill: s, Score: s.Triggers.Sum(t => t.Contains(' ') ? (text.Contains(" " + t + " ") ? 2 : 0) : (text.Contains(" " + t + " ") ? 1 : 0))))
				.Where(x => x.Score > 0).OrderByDescending(x => x.Score).ToList();
			var fallback = usable.FirstOrDefault(s => s.Key == SavingsKey) ?? usable.FirstOrDefault(s => s.TopicId == AiAgentTopic.Savings);
			if (scored.Count == 0) return fallback == null ? [] : [fallback];
			var specific = scored.Where(x => x.Skill.TopicId != AiAgentTopic.Savings).ToList();
			var pool = specific.Count > 0 ? specific : scored;
			var top = pool[0].Score;
			return pool.Where(x => x.Score >= top - 1).Take(2).Select(x => x.Skill).ToList();
		}

		public static IReadOnlyList<string> ParseTriggers(string? text) =>
			(text ?? "").Split(',').Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct().Take(40).ToList();
	}
}
