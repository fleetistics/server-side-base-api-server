using System.Globalization;

namespace api_server.AiAgent
{
	public sealed record AgentKpi(string Label, string Value);
	public sealed record AgentAction(string Text, string? Impact);
	/// <summary>What the findings are worth: <paramref name="Monthly"/> dollars a month, <paramref name="OneTime"/> dollars once.</summary>
	public sealed record AgentSavings(decimal Monthly, decimal OneTime, string Label);

	/// <summary>What one topic's calculation returns. The numbers here are the authoritative ones: the model only writes the words around them.</summary>
	public sealed record AgentFacts(string Summary, IReadOnlyList<AgentKpi> Kpis, IReadOnlyList<string> Findings, IReadOnlyList<AgentAction> Actions, AgentSavings? Savings = null);

	public sealed record AgentVehicle(int DeviceId, string Name, bool Idle, bool EngineFault, bool LowBattery, bool Offline, double? FuelLitres, double? IdleFuelLitres, double? DistanceKm);
	/// <summary><paramref name="LastSeenUtc"/>: the latest sign-in of the member; null = never.</summary>
	public sealed record AgentMember(int UserId, string Name, bool Active, bool Suspended, DateTime JoinedUtc, DateTime? LastSeenUtc);

	/// <summary>The account data the calculations read, already limited to the asking company. No emails, phones or addresses.</summary>
	public sealed record AgentData(
		DateTime NowUtc, decimal FuelPricePerGallon, int FuelPeriodDays, int InactiveAfterDays, double IdleReductionShare,
		IReadOnlyList<AgentVehicle> Vehicles, IReadOnlyList<AgentMember> Members, int PendingJoinRequests)
	{
		// The other topics: null when not asked for.
		public AgentInventory? Inventory { get; init; }
		public AgentJobs? Jobs { get; init; }
		public IReadOnlyList<AgentCase>? Cases { get; init; }
		public AgentTraining? Training { get; init; }
	}

	/// <summary>The calculations (port of the handoff's analyses.ts, on new-gen data). Pure: no database, so they are tested without one. They are also the answer when the model fails.</summary>
	public static partial class AgentFactsCalculator
	{
		public const double LitresPerGallon = 3.785411784;

		public static string Usd(decimal n) => (n < 0 ? "-$" : "$") + Math.Abs(n).ToString("N0", CultureInfo.InvariantCulture);
		public static string Usd2(decimal n) => "$" + n.ToString("N2", CultureInfo.InvariantCulture);
		private static string Gal(double litres) => (litres / LitresPerGallon).ToString("N0", CultureInfo.InvariantCulture);
		private static string S(int n, string one, string many) => n == 1 ? one : many;
		private static string Names(IEnumerable<string> names, int max = 5)
		{
			var list = names.ToList();
			return string.Join(", ", list.Take(max)) + (list.Count > max ? $" and {list.Count - max} more" : "");
		}

		public static AgentFacts Fleet(AgentData d)
		{
			var v = d.Vehicles;
			var idle = v.Where(x => x.Idle).ToList();
			var offline = v.Where(x => x.Offline).ToList();
			var engine = v.Where(x => x.EngineFault).ToList();
			var battery = v.Where(x => x.LowBattery).ToList();
			var withFuel = v.Where(x => x.FuelLitres != null).ToList();
			var noFuel = v.Count - withFuel.Count;
			var fuelL = withFuel.Sum(x => x.FuelLitres ?? 0);
			var idleL = withFuel.Sum(x => x.IdleFuelLitres ?? 0);
			// The readings cover FuelPeriodDays; a month is 30 days.
			var perMonth = d.FuelPeriodDays > 0 ? 30.0 / d.FuelPeriodDays : 1.0;
			var idleCost = withFuel.Count == 0 ? 0m : Math.Round((decimal)(idleL / LitresPerGallon * perMonth) * d.FuelPricePerGallon);
			var saving = Math.Round(idleCost * (decimal)d.IdleReductionShare);
			var share = fuelL > 0 ? idleL / fuelL : 0;
			var topIdlers = withFuel.Where(x => (x.IdleFuelLitres ?? 0) > 0).OrderByDescending(x => x.IdleFuelLitres).Take(3).ToList();

			var findings = new List<string>();
			if (v.Count == 0) findings.Add("There are no active vehicles on this account.");
			else
			{
				findings.Add($"{idle.Count} of {v.Count} vehicles are idling right now{(idle.Count > 0 ? $" ({Names(idle.Select(x => x.Name))})" : "")}.");
				if (withFuel.Count > 0)
				{
					findings.Add($"In the last {d.FuelPeriodDays} days the vehicles used {Gal(fuelL)} gal of fuel, {Gal(idleL)} gal of it idling ({(share * 100).ToString("N0", CultureInfo.InvariantCulture)}%).");
					findings.Add($"Idling cost about {Usd(idleCost)} a month at {Usd2(d.FuelPricePerGallon)}/gal.");
					foreach (var x in topIdlers) findings.Add($"{x.Name} idled {Gal(x.IdleFuelLitres ?? 0)} gal of {Gal(x.FuelLitres ?? 0)} gal used.");
				}
				if (noFuel > 0) findings.Add($"{noFuel} vehicle{S(noFuel, " has", "s have")} no fuel readings, so the fuel figures leave {S(noFuel, "it", "them")} out.");
				findings.Add(engine.Count > 0 ? $"{engine.Count} vehicle{S(engine.Count, " has", "s have")} the engine fault warning: {Names(engine.Select(x => x.Name))}." : "No vehicle has the engine fault warning.");
				if (battery.Count > 0) findings.Add($"{battery.Count} vehicle{S(battery.Count, " has", "s have")} a low battery: {Names(battery.Select(x => x.Name))}.");
				if (offline.Count > 0) findings.Add($"{offline.Count} vehicle{S(offline.Count, " has", "s have")} not reported for a day or more: {Names(offline.Select(x => x.Name))}.");
			}

			var actions = new List<AgentAction>();
			if (saving > 0) actions.Add(new($"Set an idle alert at 5 minutes and coach the drivers of the vehicles that idle most{(topIdlers.Count > 0 ? $" ({Names(topIdlers.Select(x => x.Name), 3)})" : "")}.", $"≈ {Usd(saving)}/mo if idle fuel drops by {(d.IdleReductionShare * 100).ToString("N0", CultureInfo.InvariantCulture)}%"));
			if (engine.Count > 0) actions.Add(new($"Book diagnostics for {Names(engine.Select(x => x.Name), 3)} before the fault becomes a breakdown.", "Avoids roadside repairs"));
			if (offline.Count > 0) actions.Add(new($"Check why {Names(offline.Select(x => x.Name), 3)} stopped reporting (power, device, parked indoors).", "Restores tracking"));
			if (noFuel > 0) actions.Add(new("Check that the vehicles without fuel readings report fuel use to the portal.", "Complete fuel figures"));
			if (actions.Count == 0) actions.Add(new("Nothing urgent: keep an eye on idling and warnings weekly.", null));

			var attention = engine.Count + battery.Count + offline.Count;
			var summary = withFuel.Count == 0
				? $"There are no fuel readings to measure idling yet. {attention} vehicle issue{S(attention, "", "s")} need{S(attention, "s", "")} attention."
				: $"Idling costs about {Usd(idleCost)} a month in fuel; cutting it by {(d.IdleReductionShare * 100).ToString("N0", CultureInfo.InvariantCulture)}% would save about {Usd(saving)} a month. {attention} vehicle issue{S(attention, "", "s")} need{S(attention, "s", "")} attention.";

			return new AgentFacts(summary,
				[new("Vehicles", v.Count.ToString(CultureInfo.InvariantCulture)), new("Idling now", idle.Count.ToString(CultureInfo.InvariantCulture)),
				 new("Need attention", attention.ToString(CultureInfo.InvariantCulture)), new("Idle fuel / mo", withFuel.Count == 0 ? "n/a" : Usd(idleCost))],
				findings, actions, saving > 0 ? new AgentSavings(saving, 0, $"Less idling (fuel), if idle fuel drops by {(d.IdleReductionShare * 100).ToString("N0", CultureInfo.InvariantCulture)}%") : null);
		}

		public static AgentFacts Employees(AgentData d)
		{
			var m = d.Members;
			var active = m.Where(x => x.Active).ToList();
			var suspended = m.Where(x => x.Suspended).ToList();
			var cutoff = d.NowUtc.AddDays(-d.InactiveAfterDays);
			var inactive = active.Where(x => x.LastSeenUtc == null ? x.JoinedUtc < cutoff : x.LastSeenUtc < cutoff).ToList();
			var recent = active.Where(x => x.JoinedUtc >= d.NowUtc.AddDays(-30)).ToList();

			var findings = new List<string>
			{
				$"{active.Count} active team member{S(active.Count, "", "s")}{(suspended.Count > 0 ? $" and {suspended.Count} suspended" : "")}.",
				d.PendingJoinRequests > 0 ? $"{d.PendingJoinRequests} join request{S(d.PendingJoinRequests, " is", "s are")} waiting for an answer." : "No join requests are waiting.",
				inactive.Count > 0 ? $"{inactive.Count} active member{S(inactive.Count, " has", "s have")} not signed in for {d.InactiveAfterDays} days: {Names(inactive.Select(x => x.Name))}." : $"Everyone active has signed in within {d.InactiveAfterDays} days.",
			};
			if (recent.Count > 0) findings.Add($"{recent.Count} member{S(recent.Count, " joined", "s joined")} in the last 30 days.");
			if (suspended.Count > 0) findings.Add($"Suspended: {Names(suspended.Select(x => x.Name))}.");

			var actions = new List<AgentAction>();
			if (d.PendingJoinRequests > 0) actions.Add(new($"Answer the {d.PendingJoinRequests} waiting join request{S(d.PendingJoinRequests, "", "s")}.", "People can start working"));
			if (inactive.Count > 0) actions.Add(new($"Ask {Names(inactive.Select(x => x.Name), 3)} whether they still need access, and suspend the accounts nobody uses.", "Fewer unused accounts"));
			if (actions.Count == 0) actions.Add(new("Nothing urgent: review the team list when people join or leave.", null));

			return new AgentFacts(
				$"{active.Count} people are active on the team; {d.PendingJoinRequests} join request{S(d.PendingJoinRequests, " is", "s are")} waiting and {inactive.Count} active member{S(inactive.Count, " has", "s have")} not signed in for {d.InactiveAfterDays} days.",
				[new("Active members", active.Count.ToString(CultureInfo.InvariantCulture)), new("Suspended", suspended.Count.ToString(CultureInfo.InvariantCulture)),
				 new("Join requests", d.PendingJoinRequests.ToString(CultureInfo.InvariantCulture)), new("Not signed in", inactive.Count.ToString(CultureInfo.InvariantCulture))],
				findings, actions);
		}

		// Only the parts there are: a saving can be monthly, one-time cash or both.
		private static string worth(AgentSavings s) => "about " + string.Join(" and ",
			new[] { s.Monthly > 0 ? $"{Usd(s.Monthly)} a month" : null, s.OneTime > 0 ? $"{Usd(s.OneTime)} once" : null }.OfType<string>());

		/// <summary>Savings finder: runs the topics that have data and ranks what they found by yearly value.</summary>
		public static AgentFacts Savings(AgentData d, IReadOnlyDictionary<short, AgentFacts> byTopic)
		{
			var fleet = byTopic.GetValueOrDefault(db_model.AiAssistance.AiAgentTopic.Fleet);
			var found = byTopic.Values.Where(f => f.Savings != null).OrderByDescending(f => f.Savings!.Monthly * 12 + f.Savings.OneTime).ToList();
			var monthly = found.Sum(f => f.Savings!.Monthly);
			var oneTime = found.Sum(f => f.Savings!.OneTime);
			var findings = found.Select(f => $"{f.Savings!.Label}: {worth(f.Savings)}.").ToList();
			if (findings.Count == 0) findings.Add("No measurable saving was found in the data read (vehicles, team, stock and jobs).");
			// Open quotes are growth, not a saving: shown beside the amounts, never added to them.
			if (d.Jobs is { OpenQuotes: > 0 } jobs) findings.Insert(Math.Min(findings.Count, 3), $"Growth, not a saving: {jobs.OpenQuotes} open quote{S(jobs.OpenQuotes, "", "s")} worth {Usd(jobs.OpenValue)}.");
			findings.Add("Support cases and training carry no amounts, so they are not part of this ranking.");
			var actions = found.SelectMany(f => f.Actions.Take(1)).Take(3).ToList();
			if (d.Jobs is { } open && open.ToInvoice.Count + open.OpenQuotes > 0 && byTopic.TryGetValue(db_model.AiAssistance.AiAgentTopic.Jobs, out var work)) actions.AddRange(work.Actions.Take(1));
			if (actions.Count == 0 && fleet != null) actions.AddRange(fleet.Actions.Take(1));
			if (actions.Count == 0) actions.Add(new("Connect more vehicles and data so savings can be measured.", null));
			return new AgentFacts(
				found.Count > 0 ? $"The biggest measurable opportunity is {found[0].Savings!.Label.ToLowerInvariant()}: {worth(found[0].Savings!)}. Together the opportunities found are worth about {Usd(monthly * 12 + oneTime)} in the first year."
					: "No measurable saving was found yet; more data is needed.",
				[new("Saved / month", Usd(monthly)), new("Saved / year", Usd(monthly * 12)), new("One-time cash", Usd(oneTime)), new("Opportunities", found.Count.ToString(CultureInfo.InvariantCulture))],
				findings, actions, found.Count > 0 ? new AgentSavings(monthly, oneTime, "All opportunities") : null);
		}

		/// <summary>Two topics in one question: two KPIs from each, up to four findings and three actions from each.</summary>
		public static AgentFacts Merge(IReadOnlyList<AgentFacts> parts)
		{
			if (parts.Count == 1) return parts[0];
			var savings = parts.Where(p => p.Savings != null).Select(p => p.Savings!).ToList();
			return new AgentFacts(
				string.Join(" ", parts.Select(p => p.Summary)),
				parts.SelectMany(p => p.Kpis.Take(2)).ToList(),
				parts.SelectMany(p => p.Findings.Take(4)).ToList(),
				parts.SelectMany(p => p.Actions.Take(3)).ToList(),
				savings.Count == 0 ? null : new AgentSavings(savings.Sum(x => x.Monthly), savings.Sum(x => x.OneTime), string.Join(" + ", savings.Select(x => x.Label))));
		}
	}
}
