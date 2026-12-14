using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace api_server.AiCore
{
	/// <summary>
	/// Replaces the names of things the asking user can see (vehicles, colleagues, contacts, contact companies, groups, places), e-mail addresses and
	/// phone numbers with stable placeholders (<c>[VEHICLE_1]</c>, <c>[PERSON_2]</c>, <c>[EMAIL_1]</c>) before text goes to the model vendor, and puts
	/// the names back into what the model writes (<see cref="Restore"/>).
	/// <para>
	/// Ported from the mf5 masking prototype (Handoff_masker.md, its "v2" rules), with this project's entity kinds, a placeholder for a known entity
	/// (<see cref="PlaceholderFor"/>: records built by code need no text detection), a never-mask list, and a check for placeholders the model made up
	/// (<see cref="UnknownPlaceholders"/>). It is pseudonymisation, not anonymisation: dates, counts and the shape of the activity stay visible.
	/// </para>
	/// <para>
	/// Known gaps (measured in mf5, unchanged here): names under 3 characters, typos in people's names, initials ("M. Lopez"), lower-case or everyday-word
	/// first names (Will, Mark), a bare number for a vehicle ("12"), groups and places written without a cue word, and anything not in the directory.
	/// The everyday-word guard is English only.
	/// </para>
	/// One instance per request: placeholders are numbered in order of first appearance and are stable within the instance only. Not thread-safe.
	/// </summary>
	public sealed partial class EntityMasker
	{
		private sealed record Cand(MaskEntity E, bool Partial);

		private sealed record VehicleName(MaskEntity E, string Compact, string[] Words, string Digits);

		/// <param name="directory">What the asking user may see (see <see cref="MaskEntity"/>).</param>
		/// <param name="neverMask">Phrases that must stay readable even when an entity has that name (Ask Bart: the labels of the user's menu, so "open Maintenance" never becomes "open [GROUP_1]").</param>
		public EntityMasker(IEnumerable<MaskEntity> directory, EntityMaskerOptions? options = null, IEnumerable<string>? neverMask = null)
		{
			mOptions = options ?? EntityMaskerOptions.Recommended;
			foreach (var phrase in neverMask ?? [])
			{
				var compact = NameNormalizer.Normalize(phrase).Replace(" ", "");
				if (compact.Length > 0) mNeverMask.Add(compact);
			}
			foreach (var e in directory)
			{
				if (e.Kind == MaskKind.Vehicle)
				{
					var words = NameNormalizer.Normalize(e.Name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
					var compactName = string.Concat(words);
					mVehicleNames.Add(new VehicleName(e, compactName, words, new string(compactName.Where(char.IsAsciiDigit).ToArray())));
				}
				add(e.Name, e, false);
				foreach (var id in e.Ids) add(id, e, false);
				foreach (var p in e.Partials) add(p, e, true);
			}
		}

		/// <summary>How many different placeholders this masker has issued so far (names, e-mails and phones). Logged as <c>ai_request.MaskCount</c>.</summary>
		public int PlaceholderCount => mOriginals.Count;

		/// <summary>
		/// The placeholder for an entity that code put into the prompt (a record field it knows is a name), without any text detection.
		/// The same entity gets the same placeholder as when it is found in free text.
		/// </summary>
		public string PlaceholderFor(MaskEntity entity)
		{
			var label = LabelOf(entity.Kind);
			if (!mPlaceholders.TryGetValue(entity.KindKey, out var placeholder))
			{
				mCounters[label] = mCounters.GetValueOrDefault(label) + 1;
				placeholder = $"[{label}_{mCounters[label]}]";
				mPlaceholders[entity.KindKey] = placeholder;
				mOriginals[placeholder] = entity.Name;
			}
			return placeholder;
		}

		/// <summary>The text with every name, e-mail address and phone number it recognises replaced by a placeholder.</summary>
		public MaskResult Mask(string? text)
		{
			var hits = new List<MaskHit>();
			if (string.IsNullOrEmpty(text)) return new MaskResult("", hits);

			var tokens = TokenRx().Matches(text).Select(m =>
			{
				int end = m.Index + m.Length;
				var value = m.Value;
				if (value.Length > 2 && PossessiveRx().IsMatch(value)) { end -= 2; value = value[..^2]; }
				return new Token(m.Index, end, NameNormalizer.Normalize(value), char.IsUpper(value[0]));
			}).ToList();
			var used = new bool[tokens.Count];

			// e-mail addresses and phone numbers first
			foreach (Match m in EmailRx().Matches(text)) addContact(hits, tokens, used, m, "EMAIL");
			foreach (Match m in NumberRx().Matches(text)) if (looksLikePhone(m.Value)) addContact(hits, tokens, used, m, "PHONE");

			var deferred = new List<(int I, int Len, List<Cand> Cands, string Compact)>();
			for (int len = 6; len >= 1; len--)
				for (int i = 0; i + len <= tokens.Count; i++)
				{
					if (Enumerable.Range(i, len).Any(k => used[k] || tokens[k].Norm.Length == 0)) continue;
					var compact = string.Concat(tokens.Skip(i).Take(len).Select(t => t.Norm.Replace(" ", "")));
					if (mNeverMask.Contains(compact)) continue;
					if (!mIndex.TryGetValue(compact, out var cands)) continue;
					bool single = len == 1;
					bool capital = tokens[i].Capital;
					bool common = single && CommonWords.Contains(tokens[i].Norm);
					var basic = cands.Where(c =>
					{
						if (common) return false;                               // an ordinary word, whatever the directory calls something
						if (c.Partial && !capital) return false;                // a first or last name alone only when written like a name
						if (c.Partial && !mOptions.PartialNames) return false;
						return true;
					}).ToList();
					var kept = !mOptions.GroupPlaceCue ? basic : basic.Where(c => !needsCue(c.E.Kind) || hasCue(text, tokens, i, i + len - 1)).ToList();
					if (kept.Count == 0 && basic.Count > 0) deferred.Add((i, len, basic, compact));   // maybe the second item of "Main Depot and Customer Site 4"
					if (kept.Count == 0) continue;

					var keys = kept.Select(c => c.E.KindKey).Distinct().ToArray();
					bool ambiguous = keys.Length > 1;
					addHit(hits, text, tokens[i].Start, tokens[i + len - 1].End, LabelOf(kept[0].E.Kind), keys, ambiguous, kept.All(c => c.Partial), kept[0].E, compact, fuzzy: false);
					for (int k = i; k < i + len; k++) used[k] = true;
				}

			// a group or place with no cue of its own, listed after one that has: "between Main Depot and Customer Site 4", "Houston, Dallas Yard"
			foreach (var d in deferred.OrderBy(e => e.I))
			{
				if (Enumerable.Range(d.I, d.Len).Any(k => used[k])) continue;
				int p = d.I - 1;
				bool comma = p >= 0 && text.AsSpan(tokens[p].End, tokens[d.I].Start - tokens[p].End).Contains(',');
				int before = comma ? p : p - 1;                                 // the token that ends the previous item
				if (!comma && !(p >= 1 && (tokens[p].Norm is "and" or "or" or "vs" or "versus" or "with" or "than"))) continue;
				if (before < 0) continue;
				var prev = hits.FirstOrDefault(h => h.End == tokens[before].End && h.Label is "GROUP" or "PLACE");
				if (prev == null) continue;
				var cands = d.Cands.Where(c => LabelOf(c.E.Kind) == prev.Label).ToList();
				if (cands.Count == 0) continue;
				var keys = cands.Select(c => c.E.KindKey).Distinct().ToArray();
				addHit(hits, text, tokens[d.I].Start, tokens[d.I + d.Len - 1].End, prev.Label, keys, keys.Length > 1, false, cands[0].E, d.Compact, fuzzy: false);
				for (int k = d.I; k < d.I + d.Len; k++) used[k] = true;
			}

			if (mOptions.Fuzzy) fuzzyPass(hits, text, tokens, used);

			var sb = new StringBuilder();
			int pos = 0;
			foreach (var h in hits.OrderBy(e => e.Start))
			{
				sb.Append(text, pos, h.Start - pos).Append(h.Placeholder);
				pos = h.End;
			}
			sb.Append(text, pos, text.Length - pos);
			return new MaskResult(sb.ToString(), hits);
		}

		/// <summary>What the model wrote, with every placeholder this masker issued turned back into the name. Placeholders it never issued stay as they are.</summary>
		public string Restore(string? text) =>
			string.IsNullOrEmpty(text) ? "" : AnyPlaceholderRx().Replace(text, m => mOriginals.GetValueOrDefault(m.Value) ?? m.Value);

		/// <summary>
		/// Placeholder-like strings in a model reply that this masker never issued: <c>[VEHICLE_9]</c> when only 3 vehicles were sent, or a mangled
		/// <c>VEHICLE_1</c> without brackets. An assistant treats a reply with any of these as a bad reply (retry, then fall back), because restoring it
		/// would show the user a token instead of a name.
		/// </summary>
		public IReadOnlyList<string> UnknownPlaceholders(string? text)
		{
			if (string.IsNullOrEmpty(text)) return [];
			var unknown = new List<string>();
			foreach (Match m in LoosePlaceholderRx().Matches(text))
			{
				var exact = m.Value.StartsWith('[') && m.Value.EndsWith(']');
				if (!exact || !mOriginals.ContainsKey(m.Value)) unknown.Add(m.Value);
			}
			return unknown;
		}

		/// <summary>A JSON document with every string value masked, except fields that only say what kind of row it is.</summary>
		public string MaskJson(string json)
		{
			var node = JsonNode.Parse(json);
			walk(node);
			return node?.ToJsonString() ?? "";
		}

		public static string LabelOf(MaskKind kind) => kind switch
		{
			MaskKind.Vehicle => "VEHICLE",
			MaskKind.Person => "PERSON",
			MaskKind.Contact => "CONTACT",
			MaskKind.Company => "COMPANY",
			MaskKind.Group => "GROUP",
			MaskKind.Place => "PLACE",
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		private static bool needsCue(MaskKind kind) => kind is MaskKind.Group or MaskKind.Place;

		private readonly record struct Token(int Start, int End, string Norm, bool Capital);

		private static readonly HashSet<string> KeepFields = new(StringComparer.OrdinalIgnoreCase) { "tool", "shape", "state", "kind", "severity" };

		private void walk(JsonNode? node)
		{
			if (node is JsonObject obj)
			{
				foreach (var key in obj.Select(e => e.Key).ToList())
				{
					if (obj[key] is JsonValue v && v.TryGetValue<string>(out var s)) { if (!KeepFields.Contains(key)) obj[key] = Mask(s).Text; }
					else walk(obj[key]);
				}
			}
			else if (node is JsonArray arr)
			{
				for (int i = 0; i < arr.Count; i++)
				{
					if (arr[i] is JsonValue v && v.TryGetValue<string>(out var s)) arr[i] = Mask(s).Text;
					else walk(arr[i]);
				}
			}
		}

		private static readonly HashSet<string> CueBefore = new(StringComparer.Ordinal)
		{
			"in","at","within","inside","outside","near","from","to","into","by","for","of","under","across","around","toward","towards","between","called","named",
			"group","groups","team","teams","fleet","region","zone","geofence","site","location","area","depot","yard","branch","division","department"
		};
		private static readonly HashSet<string> CueAfter = new(StringComparer.Ordinal)
		{
			"group","groups","team","teams","fleet","region","zone","geofence","site","location","area","depot","yard","branch","division","department","vehicles","drivers","trucks","assets"
		};
		private static readonly HashSet<string> Determiners = new(StringComparer.Ordinal) { "the", "our", "my", "all", "every", "each", "this", "that" };

		/// <summary>Is the window tokens[first..last] introduced or followed by a word that says "this is a group or place"? Punctuation between breaks the link.</summary>
		private static bool hasCue(string text, List<Token> tokens, int first, int last)
		{
			bool plainGap(int from, int to) => text.AsSpan(from, to - from).Trim().Length == 0;
			int p = first - 1;
			if (p >= 0 && plainGap(tokens[p].End, tokens[first].Start))
			{
				if (CueBefore.Contains(tokens[p].Norm)) return true;
				// "in the Houston group", "for our Dallas Yard": step over the determiner
				if (Determiners.Contains(tokens[p].Norm) && p > 0 && plainGap(tokens[p - 1].End, tokens[p].Start) && CueBefore.Contains(tokens[p - 1].Norm)) return true;
			}
			int n = last + 1;
			return n < tokens.Count && plainGap(tokens[last].End, tokens[n].Start) && CueAfter.Contains(tokens[n].Norm);
		}

		private void addHit(List<MaskHit> hits, string text, int start, int end, string label, string[] keys, bool ambiguous, bool partial, MaskEntity first, string compact, bool fuzzy)
		{
			var mapKey = ambiguous ? "?" + compact : keys[0];
			if (!mPlaceholders.TryGetValue(mapKey, out var placeholder))
			{
				mCounters[label] = mCounters.GetValueOrDefault(label) + 1;
				placeholder = $"[{label}_{mCounters[label]}{(ambiguous ? "?" : "")}]";
				mPlaceholders[mapKey] = placeholder;
				// an ambiguous name comes back as it was typed; a known one as the entity's name (a masked plate comes back as the vehicle's name)
				mOriginals[placeholder] = ambiguous ? text.Substring(start, end - start) : first.Name;
			}
			hits.Add(new MaskHit(start, end, label, placeholder, keys, ambiguous, partial, fuzzy));
		}

		/// <summary>
		/// Vehicle names written with a typo, or with middle words left out. Only windows no exact rule took. Guards: at least 4 letters (or a code with digits
		/// and 7+ characters), not made only of everyday words, a one-word window needs a digit, EVERY DIGIT MUST MATCH (Truck 41 is not Truck 4 or Truck 14),
		/// and the best match must be one name (two different names tied: nothing is masked).
		/// </summary>
		private void fuzzyPass(List<MaskHit> hits, string text, List<Token> tokens, bool[] used)
		{
			if (mVehicleNames.Count == 0) return;
			for (int len = 6; len >= 1; len--)
				for (int i = 0; i + len <= tokens.Count; i++)
				{
					if (Enumerable.Range(i, len).Any(k => used[k] || tokens[k].Norm.Length == 0)) continue;
					var words = tokens.Skip(i).Take(len).SelectMany(t => t.Norm.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
					var compact = string.Concat(words);
					if (mNeverMask.Contains(compact)) continue;
					var digits = new string(compact.Where(char.IsAsciiDigit).ToArray());
					bool hasDigitWord = words.Any(w => w.Any(char.IsAsciiDigit));
					// a window starts and ends on a word of its own, never on "is", "of", "for" (it would swallow it)
					if (CommonWords.Contains(tokens[i].Norm) || CommonWords.Contains(tokens[i + len - 1].Norm)) continue;
					bool distinctive = compact.Count(char.IsLetter) >= 4 || (hasDigitWord && compact.Length >= 7);
					if (!distinctive || (len == 1 && !hasDigitWord) || words.All(w => CommonWords.Contains(w))) continue;

					// 1. a typo: the same digits, one letter off
					var typo = new List<(VehicleName A, int D)>();
					foreach (var a in mVehicleNames)
					{
						if (a.Digits != digits || a.Compact == compact || Math.Abs(a.Compact.Length - compact.Length) > 2) continue;
						int d = osaDistance(compact, a.Compact);
						if (d <= 1) typo.Add((a, d));                               // one slip only: two edits turn "South" into "North"
					}
					List<VehicleName>? found = null;
					if (typo.Count > 0) { int best = typo.Min(e => e.D); found = typo.Where(e => e.D == best).Select(e => e.A).ToList(); }
					// 2. middle words left out ("10 LR Mini" for "10 - LR BR Green Mini"): the window's words in the name's order, about half or more of the name
					else if (words.Count >= 2 && (hasDigitWord || words.Any(w => w.Length >= 5 && !CommonWords.Contains(w))))
					{
						var sub = mVehicleNames.Where(a => a.Words.Length > words.Count && isSubsequence(words, a.Words) && words.Sum(w => w.Length) * 2 >= a.Compact.Length).ToList();
						if (sub.Count > 0) found = sub;
					}
					if (found == null) continue;
					var names = found.Select(a => a.Compact).Distinct().ToList();
					if (names.Count > 1) continue;                              // two different names: cannot tell which one was meant
					var keys = found.Select(a => a.E.KindKey).Distinct().ToArray();
					addHit(hits, text, tokens[i].Start, tokens[i + len - 1].End, "VEHICLE", keys, keys.Length > 1, false, found[0].E, names[0], fuzzy: true);
					for (int k = i; k < i + len; k++) used[k] = true;
				}
		}

		private static bool isSubsequence(List<string> small, string[] whole)
		{
			int j = 0;
			foreach (var w in whole) if (j < small.Count && small[j] == w) j++;
			return j == small.Count;
		}

		/// <summary>Edit distance with one swap of neighbours counted as one edit.</summary>
		private static int osaDistance(string a, string b)
		{
			var d = new int[a.Length + 1, b.Length + 1];
			for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
			for (int j = 0; j <= b.Length; j++) d[0, j] = j;
			for (int i = 1; i <= a.Length; i++)
				for (int j = 1; j <= b.Length; j++)
				{
					int cost = a[i - 1] == b[j - 1] ? 0 : 1;
					d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
					if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
				}
			return d[a.Length, b.Length];
		}

		private void addContact(List<MaskHit> hits, List<Token> tokens, bool[] used, Match m, string label)
		{
			for (int k = 0; k < tokens.Count; k++) if (tokens[k].Start < m.Index + m.Length && tokens[k].End > m.Index) used[k] = true;
			var key = label + ":" + m.Value.ToLowerInvariant();
			if (!mPlaceholders.TryGetValue(key, out var placeholder))
			{
				mCounters[label] = mCounters.GetValueOrDefault(label) + 1;
				placeholder = $"[{label}_{mCounters[label]}]";
				mPlaceholders[key] = placeholder;
				mOriginals[placeholder] = m.Value;
			}
			hits.Add(new MaskHit(m.Index, m.Index + m.Length, label, placeholder, [label], false, false, false));
		}

		private static bool looksLikePhone(string text)
		{
			var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
			if (digits.Length is < 7 or > 15) return false;
			if (DateLikeRx().IsMatch(text.Trim().TrimStart('(').Trim())) return false;     // 2026-11-17, 10/28/2026
			if (text.StartsWith('+') || text.Contains('(')) return true;
			int groups = DigitRunRx().Matches(text).Count;
			return groups >= 3 || (groups == 2 && digits.Length == 7) || (groups == 1 && digits.Length is 10 or 11);
		}

		private void add(string text, MaskEntity e, bool partial)
		{
			var compact = NameNormalizer.Normalize(text).Replace(" ", "");
			if (compact.Length < 3) return;
			if (!mIndex.TryGetValue(compact, out var list)) mIndex[compact] = list = new();
			if (!list.Any(c => c.E.KindKey == e.KindKey && c.Partial == partial)) list.Add(new Cand(e, partial));
		}

		private readonly EntityMaskerOptions mOptions;
		private readonly HashSet<string> mNeverMask = new(StringComparer.Ordinal);
		private readonly List<VehicleName> mVehicleNames = new();
		private readonly Dictionary<string, List<Cand>> mIndex = new(StringComparer.Ordinal);
		private readonly Dictionary<string, string> mPlaceholders = new(StringComparer.Ordinal);
		private readonly Dictionary<string, string> mOriginals = new(StringComparer.Ordinal);
		private readonly Dictionary<string, int> mCounters = new(StringComparer.Ordinal);

		[GeneratedRegex(@"[\p{L}\p{N}]+(?:[-_/.’'][\p{L}\p{N}]+)*")]
		private static partial Regex TokenRx();
		[GeneratedRegex(@"['’][sS]$")]
		private static partial Regex PossessiveRx();
		[GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+")]
		private static partial Regex EmailRx();
		[GeneratedRegex(@"(?<![\w+])(?:\+|\(\s*)?\d[\d ().\-]{5,}\d(?![\w:])")]
		private static partial Regex NumberRx();
		[GeneratedRegex(@"^\d{4}-\d{1,2}-\d{1,2}$|^\d{1,2}[./-]\d{1,2}[./-]\d{2,4}$")]
		private static partial Regex DateLikeRx();
		[GeneratedRegex(@"\d+")]
		private static partial Regex DigitRunRx();
		[GeneratedRegex(@"\[(?:VEHICLE|PERSON|CONTACT|COMPANY|GROUP|PLACE|EMAIL|PHONE)_\d+\??\]")]
		private static partial Regex AnyPlaceholderRx();
		/// <summary>A placeholder with or without its brackets (the model sometimes drops them).</summary>
		[GeneratedRegex(@"\[?\b(?:VEHICLE|PERSON|CONTACT|COMPANY|GROUP|PLACE|EMAIL|PHONE)_\d+\??\]?")]
		private static partial Regex LoosePlaceholderRx();

		/// <summary>Everyday English words (plus the words of a fleet question): a one-word name equal to one of these is never masked. From the mf5 prototype, written without looking at its test fleet.</summary>
		public static readonly HashSet<string> CommonWords = new(StringComparer.Ordinal)
		{
			"a","about","above","account","after","again","all","also","am","an","and","any","are","as","asset","assets","at","available","back","be","because","been","before","between","bill","both","but","by",
			"can","case","cases","company","customer","customers","day","days","did","do","does","done","down","drive","driven","driver","drivers","during","each","end","every","first","fleet","for","from","frank",
			"get","give","go","good","grace","great","group","groups","had","has","have","he","her","here","high","him","his","home","hour","hours","how","if","in","into","is","it","its","job","jobs","just","know",
			"last","least","less","like","list","long","look","made","make","many","mark","may","me","month","months","more","most","move","moving","much","must","my","name","need","new","next","no","not","now","of",
			"off","old","on","one","only","open","or","order","orders","other","our","out","over","own","past","per","pick","please","report","reporting","rich","right","sales","same","say","see","service","she",
			"should","show","since","so","some","start","still","stop","support","take","than","that","the","their","them","then","there","these","they","this","those","through","time","times","to","today","top",
			"total","trip","trips","truck","trucks","two","under","up","us","use","used","user","users","vehicle","vehicles","was","way","we","week","weeks","well","were","what","when","where","which","while","who",
			"will","with","within","without","work","would","year","years","yes","yesterday","you","your",
		};
	}
}
