using System.Text.RegularExpressions;

namespace api_server.AiBart
{
	/// <summary>A built-in topic. <paramref name="ScreenPath"/> is the menu path it points at (null = not a menu screen, e.g. the top bar); a topic whose screen the user cannot see is never used.</summary>
	public sealed record KbTopic(string Id, string[] Keywords, string? ScreenPath, string? Target, string Answer);

	/// <summary>A staff correction as the brain uses it.</summary>
	public sealed record BartTrainingItem(long EntryId, string Query, string? ScreenPath, string CorrectionText, int? CompanyId);

	/// <summary>What the brain returns for one question.</summary>
	public sealed record BartAnswer(
		string Text,
		string? ScreenPath,
		string? ScreenRoute,
		string? Target,
		bool Capture,
		bool Escalate,
		short SourceId,
		string? TopicId = null,
		long? VerifiedFromEntryId = null,
		string? Model = null,
		string? Provider = null,
		short ModelCalls = 0,
		int InputTokens = 0,
		int OutputTokens = 0,
		string? ErrorCode = null);

	/// <summary>
	/// Bart's built-in knowledge: topics, small talk, screen-name matching and the verified-answer (staff correction) matcher. Pure functions; every one takes the
	/// screens the user can see, because Bart never answers about, or points at, anything else. Port of the knowledge-base part of the prototype's bart-ai.jsx.
	/// <para>
	/// The prototype had 18 topics written for the design's portal. This list keeps only what the real portal does today, in its words (checked against the portal source
	/// on 14 Dec 2026). Where a feature is not built yet there is no topic: the screen-name rule still says where the menu entry is, and support staff add the how-to as corrections.
	/// </para>
	/// </summary>
	public static class BartKb
	{
		public static readonly IReadOnlyList<KbTopic> Topics =
		[
			new("add-user", ["add a user", "add user", "new user", "invite", "invitation", "join code", "add an employee", "add a colleague", "add a team member"], "Admin › User Management", "Invite Users",
				"To invite someone:\n1. Open Admin › User Management.\n2. Click Invite Users in the page header.\n3. Enter their email, choose a role and a group, add a note if you like and send. You also get a join code you can copy and share.\nThe Invites & Join tab lists open invitations and requests to join."),
			new("profile", ["my profile", "profile settings", "profile", "my account"], null, "User menu",
				"Click your initials in the top-right corner and choose Profile Settings."),
			new("password", ["password", "reset my password", "forgot", "log in", "login", "cannot sign in", "can't sign in"], null, null,
				"If you can't sign in, use the password-reset link on the sign-in page: enter your email and follow the link we send you. If you are signed in and need your password changed, ask a company administrator or open a support case."),
			new("theme", ["dark mode", "light mode", "theme", "dark theme"], null, "User menu",
				"Click your initials in the top-right corner and pick Theme: Light, Dark or System."),
			new("time-clock", ["clock in", "clock out", "time clock", "break", "pto", "time off"], null, "Time Clock",
				"Use Time Clock in the top bar to clock in or out and to start or end a break. Submit for PTO is in the same menu."),
			new("support-case", ["support case", "open a case", "new case", "ticket", "report a system issue", "system issue", "report a problem", "something is wrong"], "Support & Training › Support Cases", "Case",
				"Click Case in the top bar: it opens Support & Training › Support Cases. If you need an answer now, use Contact in the top bar for the support phone number."),
			new("contact", ["contact support", "phone number", "call support", "speak to someone", "talk to a person"], null, "Contact",
				"Click Contact in the top bar for the support phone number. To leave details for us, open a case with Case in the top bar."),
			new("map", ["where is my truck", "where is my vehicle", "live position", "tracking", "show the map", "satellite"], "Map", "Map type",
				"Open Map in the left menu. The Map type control switches between the street, satellite and other base maps."),
		];

		public static readonly string Greeting = "Hi, I’m Bart, your Fleetistics AI agent. Ask me how to do anything in the portal and I’ll show you where it is.";
		public static readonly string NotCertain = "I’m not certain about that one yet. I can open a support case with this conversation attached, or have someone call you back — use the links below.";

		public static readonly Regex HelpRx = new(@"\b(how|where|find|create|add|reset|change|set ?up|open|show|can i|do i|make|edit|delete|remove|export|schedule|invite|locate|get to)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
		public static readonly Regex SmallTalkRx = new(@"^\s*(hi|hello|hey|yo|thanks|thank you|thx|ok|okay|good (morning|afternoon|evening)|bye)\b[\s!.?]*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

		/// <summary>Two key words must match, as a share of all distinct key words of both questions (Jaccard), for a correction to count as the answer.</summary>
		public const double VerifiedMinSimilarity = 0.5;

		private static readonly HashSet<string> Stop = new("the a an to of and or for in on my i me is it do how can what where with you your we our this that be are am please".Split(' '));
		private static readonly Regex NotKeyChar = new(@"[^a-z0-9\s-]", RegexOptions.Compiled);

		/// <summary>Key words of a question: lower case, punctuation removed, 3+ letters, common words dropped.</summary>
		public static IReadOnlyList<string> Tokens(string? text) =>
			NotKeyChar.Replace((text ?? "").ToLowerInvariant(), " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2 && !Stop.Contains(w)).ToList();

		/// <summary>Shared key words ÷ all distinct key words of both, 0…1.</summary>
		public static double Similarity(string? a, string? b)
		{
			var setA = Tokens(a).ToHashSet();
			var setB = Tokens(b).ToHashSet();
			if (setA.Count == 0 || setB.Count == 0) return 0;
			var shared = setA.Count(setB.Contains);
			return (double)shared / (setA.Count + setB.Count - shared);
		}

		/// <summary>The built-in topic with the most matched keyword characters, skipping topics whose screen the user cannot see.</summary>
		public static KbTopic? MatchTopic(string question, IReadOnlyList<BartScreen> screens)
		{
			var text = (question ?? "").ToLowerInvariant();
			KbTopic? best = null;
			var bestScore = 0;
			foreach (var topic in Topics)
			{
				if (topic.ScreenPath != null && BartScreens.Find(screens, topic.ScreenPath) == null) continue;
				var score = topic.Keywords.Where(text.Contains).Sum(k => k.Length);
				if (score > bestScore) { best = topic; bestScore = score; }
			}
			return best;
		}

		private static readonly Regex NotNameChar = new(@"[^a-z0-9&\s-]", RegexOptions.Compiled);

		/// <summary>A visible screen whose name appears in the question as whole words (a plural is allowed); the longest name wins.</summary>
		public static BartScreen? MatchScreen(string question, IReadOnlyList<BartScreen> screens)
		{
			var text = " " + NotNameChar.Replace((question ?? "").ToLowerInvariant(), " ") + " ";
			BartScreen? best = null;
			foreach (var screen in screens)
			{
				var name = screen.Name.ToLowerInvariant();
				if (name.Length < 3) continue;
				if ((text.Contains(" " + name + " ") || text.Contains(" " + name + "s ")) && (best == null || name.Length > best.Name.Length)) best = screen;
			}
			return best;
		}

		/// <summary>Corrections this user may be answered with: switched on, text present, screen visible to the user, and for their company (or for all).</summary>
		public static IReadOnlyList<BartTrainingItem> UsableCorrections(IEnumerable<BartTrainingItem> set, IReadOnlyList<BartScreen> screens, int companyId) =>
			set.Where(e => !string.IsNullOrWhiteSpace(e.CorrectionText) && (e.ScreenPath == null || BartScreens.Find(screens, e.ScreenPath) != null) && (e.CompanyId == null || e.CompanyId == companyId)).ToList();

		/// <summary>The best correction with similarity ≥ 0.5; the first wins on a tie (pass the set newest first).</summary>
		public static BartTrainingItem? MatchCorrection(string question, IReadOnlyList<BartTrainingItem> usable)
		{
			BartTrainingItem? best = null;
			var bestSimilarity = 0.0;
			foreach (var item in usable)
			{
				var similarity = Similarity(question, item.Query);
				if (similarity > bestSimilarity) { best = item; bestSimilarity = similarity; }
			}
			return bestSimilarity >= VerifiedMinSimilarity ? best : null;
		}

		/// <summary>The screen-name answer plus the authored guidance (overview, then up to 10 numbered steps) when the screen has any.</summary>
		private static string WithGuidance(string text, BartScreenDoc? doc)
		{
			if (doc == null) return text;
			var parts = new List<string> { text };
			if (!string.IsNullOrWhiteSpace(doc.Overview)) parts.Add(doc.Overview.Trim());
			if (doc.Steps.Count > 0) parts.Add(string.Join("\n", doc.Steps.Take(BartPrompt.MaxGuidanceSteps).Select((s, i) => $"{i + 1}. {s}")));
			return string.Join("\n", parts);
		}

		/// <summary>Built-in answer: small talk → topic → screen name → "not certain, escalate".</summary>
		public static BartAnswer LocalAnswer(string question, IReadOnlyList<BartScreen> screens)
		{
			if (SmallTalkRx.IsMatch(question))
			{
				var text = question.Contains("thank", StringComparison.OrdinalIgnoreCase) || question.Contains("thx", StringComparison.OrdinalIgnoreCase)
					? "You’re welcome! Anything else I can help you find?"
					: "Hi! I’m Bart, your Fleetistics AI agent. Ask me how to do something in the portal and I’ll show you where it is.";
				return new BartAnswer(text, null, null, null, false, false, db_model.AiAssistance.AiBartSource.BuiltIn);
			}
			var topic = MatchTopic(question, screens);
			if (topic != null)
			{
				var screen = BartScreens.Find(screens, topic.ScreenPath);
				return new BartAnswer(topic.Answer, screen?.Breadcrumb, screen?.Path, topic.Target, true, false, db_model.AiAssistance.AiBartSource.BuiltIn, TopicId: topic.Id);
			}
			var named = MatchScreen(question, screens);
			if (named != null)
				return new BartAnswer(WithGuidance($"You’ll find {named.Name} in the left menu under {named.Breadcrumb}.", named.Doc), named.Breadcrumb, named.Path, null, true, false, db_model.AiAssistance.AiBartSource.BuiltIn);
			return new BartAnswer(NotCertain, null, null, null, false, true, db_model.AiAssistance.AiBartSource.BuiltIn);
		}
	}
}
