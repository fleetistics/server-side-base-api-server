using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using db_model.MapIcons;

namespace api_server.MapIcons
{
	/// <summary>One colour of an icon, read from the pack and cleaned: what the importer stores.</summary>
	/// <param name="Svg">The sanitizer's output, never the bytes of the zip.</param>
	/// <param name="SvgKey">Name the SVG is stored under (hash of <paramref name="Svg"/>).</param>
	/// <param name="Preview">The pack's PNG preview, or null when it has none or it is unusable (a warning says which).</param>
	public sealed record MapIconPackFile(short ColorId, byte[] Svg, string SvgKey, string? OriginalFileName, byte[]? Preview, string? PreviewKey);

	/// <summary>An icon of the pack with all four colours, ready to import.</summary>
	public sealed record MapIconPackIcon(string Code, string Name, short CategoryId, IReadOnlyList<MapIconPackFile> Files);

	/// <summary>A problem with one icon (<see cref="Code"/> is the pack id) or with the pack itself (empty code).</summary>
	public sealed record MapIconPackIssue(string Code, string Message);

	/// <summary>What <see cref="MapIconPackReader"/> found in a zip. Nothing is stored or written to the database from here.</summary>
	public sealed class MapIconPack
	{
		/// <summary>Set when the whole pack is refused (not a zip, no manifest, over a limit). Then nothing else is filled.</summary>
		public string? Error { get; set; }

		/// <summary>Icons that passed every check, in the order of the manifest.</summary>
		public List<MapIconPackIcon> Icons { get; } = [];

		/// <summary>Icons that were left out, each with the reason. An icon is never imported with fewer than its four colours.</summary>
		public List<MapIconPackIssue> Rejected { get; } = [];

		/// <summary>Things worth knowing about icons that were still accepted (an unusable preview, markup the sanitizer removed).</summary>
		public List<MapIconPackIssue> Warnings { get; } = [];

		/// <summary>Entries of the zip that no manifest row refers to (the first few names).</summary>
		public List<string> Ignored { get; } = [];

		public int IgnoredCount { get; set; }

		/// <summary>Distinct icon ids in the manifest, whether or not they passed.</summary>
		public int IconsInManifest { get; set; }
	}

	/// <summary>
	/// Reads an icon pack in the layout of <c>Map Icons.zip</c> (companyMapIcons_spec.md section 6.4): <c>index.csv</c> lists one row per file,
	/// with <c>id</c>, <c>name</c>, <c>section</c>, <c>original_file</c>, <c>color</c>, <c>svg</c> and <c>png</c> (paths inside the
	/// zip, relative to the manifest). The pack's <c>section</c> is the library category of the icon; a <c>source</c> column, which older
	/// packs have, is not used and need not be there. The zip is only read in memory, never extracted, and every size is bounded while reading, so a hostile
	/// zip can neither write outside anything nor grow without limit.
	/// </summary>
	public sealed class MapIconPackReader
	{
		public const long MaxZipBytes = 64L * 1024 * 1024;
		public const int MaxEntries = 5_000;
		public const long MaxExpandedBytes = 256L * 1024 * 1024;
		public const int MaxPngBytes = 256 * 1024;
		public const int MaxManifestBytes = 4 * 1024 * 1024;
		public const int MaxManifestRows = 5_000;

		/// <summary>The central directory is read whole before any entry is looked at; this keeps that read small whatever the entry count says.</summary>
		private const long MaxDirectoryBytes = 4 * 1024 * 1024;

		private const int MaxCodeLength = 100;
		private const int MaxNameLength = 200;
		private const int MaxOriginalFileNameLength = 260;
		private const int MaxIgnoredListed = 50;

		private static readonly Regex CodePattern = new(@"^[a-z0-9][a-z0-9_-]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
		private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

		/// <summary>The pack's section names, as the library's categories. "Alerts" is the asset alert category.</summary>
		private static readonly Dictionary<string, short> Categories = new(StringComparer.OrdinalIgnoreCase)
		{
			["Weather"] = MapIconCategory.Weather,
			["Assets"] = MapIconCategory.Assets,
			["Alerts"] = MapIconCategory.AssetAlert,
			["Road, HOS & other"] = MapIconCategory.Road,
			["road"] = MapIconCategory.Road,
			["Map controls & app"] = MapIconCategory.Controls,
			["controls"] = MapIconCategory.Controls,
		};

		private static readonly (string Name, short Id)[] Colors =
		[
			("blue", MapIconColor.Blue),
			("orange", MapIconColor.Orange),
			("red", MapIconColor.Red),
			("black", MapIconColor.Black),
		];

		private readonly ISvgIconSanitizer mSanitizer;

		public MapIconPackReader(ISvgIconSanitizer sanitizer)
		{
			mSanitizer = sanitizer;
		}

		public MapIconPack Read(Stream zip, CancellationToken cancellationToken)
		{
			var pack = new MapIconPack();
			try
			{
				ReadCore(zip, pack, cancellationToken);
			}
			catch (InvalidDataException)
			{
				return Refuse(pack, "The file is not a readable zip archive.");
			}
			return pack;
		}

		private void ReadCore(Stream zip, MapIconPack pack, CancellationToken cancellationToken)
		{
			// ZipArchive needs a seekable stream and would buffer a non-seekable one without limit, so that case is copied here, bounded.
			var stream = zip;
			if (!zip.CanSeek)
			{
				var copy = new MemoryStream();
				var chunk = new byte[81920];
				int read;
				while ((read = zip.Read(chunk, 0, chunk.Length)) > 0)
				{
					if (copy.Length + read > MaxZipBytes)
					{
						Refuse(pack, $"The zip file is larger than {MaxZipBytes / (1024 * 1024)} MB.");
						return;
					}
					copy.Write(chunk, 0, read);
				}
				stream = copy;
			}
			if (stream.Length > MaxZipBytes)
			{
				Refuse(pack, $"The zip file is larger than {MaxZipBytes / (1024 * 1024)} MB.");
				return;
			}

			// Said by the zip's own end record before any entry is read, so a zip that claims a million entries is refused up front.
			if (!TryReadEndRecord(stream, out var declaredEntries, out var directoryBytes))
			{
				Refuse(pack, "The file is not a readable zip archive.");
				return;
			}
			if (declaredEntries > MaxEntries || directoryBytes > MaxDirectoryBytes)
			{
				Refuse(pack, $"The zip has more than {MaxEntries} entries.");
				return;
			}
			stream.Position = 0;

			using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
			if (archive.Entries.Count > MaxEntries)
			{
				Refuse(pack, $"The zip has more than {MaxEntries} entries.");
				return;
			}

			var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
			long expanded = 0;
			foreach (var entry in archive.Entries)
			{
				if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
				{
					continue;
				}
				var name = Normalize(entry.FullName);
				if (name == null)
				{
					NoteIgnored(pack, entry.FullName);
					continue;
				}
				if (!entries.TryAdd(name, entry))
				{
					Refuse(pack, $"The zip has two entries named '{name}'.");
					return;
				}
				expanded += entry.Length;
				if (expanded > MaxExpandedBytes)
				{
					Refuse(pack, $"The zip expands to more than {MaxExpandedBytes / (1024 * 1024)} MB.");
					return;
				}
			}

			var manifestName = FindManifest(entries.Keys, out var manifestProblem);
			if (manifestName == null)
			{
				Refuse(pack, manifestProblem!);
				return;
			}
			var manifestDirectory = manifestName.Contains('/') ? manifestName[..(manifestName.LastIndexOf('/') + 1)] : "";

			var manifestBytes = ReadBounded(entries[manifestName], MaxManifestBytes);
			if (manifestBytes == null)
			{
				Refuse(pack, $"index.csv is larger than {MaxManifestBytes / (1024 * 1024)} MB.");
				return;
			}

			List<List<string>> rows;
			try
			{
				rows = MapIconCsv.Parse(new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(manifestBytes), MaxManifestRows + 1);
			}
			catch (Exception e) when (e is FormatException or DecoderFallbackException)
			{
				Refuse(pack, e is FormatException ? e.Message : "index.csv is not valid UTF-8.");
				return;
			}
			if (rows.Count == 0)
			{
				Refuse(pack, "index.csv is empty.");
				return;
			}

			var header = rows[0].Select((h, i) => (Name: h.Trim().ToLowerInvariant(), Index: i)).GroupBy(h => h.Name).ToDictionary(g => g.Key, g => g.First().Index);
			foreach (var required in new[] { "id", "name", "section", "color", "svg" })
			{
				if (!header.ContainsKey(required))
				{
					Refuse(pack, $"index.csv has no '{required}' column.");
					return;
				}
			}

			string Cell(List<string> row, string column) => header.TryGetValue(column, out var index) && index < row.Count ? row[index].Trim() : "";

			// One group per icon id, in order of first appearance.
			var groups = new Dictionary<string, List<ManifestRow>>(StringComparer.Ordinal);
			var order = new List<string>();
			for (var n = 1; n < rows.Count; n++)
			{
				var row = rows[n];
				var code = Cell(row, "id");
				if (code.Length == 0 || code.Length > MaxCodeLength || !CodePattern.IsMatch(code))
				{
					pack.Rejected.Add(new MapIconPackIssue(code, $"Row {n + 1} of index.csv has no usable id (lower-case letters, digits, '-' and '_', up to {MaxCodeLength} characters)."));
					continue;
				}
				if (!groups.TryGetValue(code, out var list))
				{
					groups[code] = list = [];
					order.Add(code);
				}
				list.Add(new ManifestRow(n + 1, Cell(row, "name"), Cell(row, "section"), Cell(row, "original_file"), Cell(row, "color"), Cell(row, "svg"), Cell(row, "png")));
			}
			pack.IconsInManifest = order.Count + pack.Rejected.Count;

			var used = new HashSet<string>(StringComparer.Ordinal) { manifestName };
			foreach (var code in order)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var icon = BuildIcon(code, groups[code], entries, manifestDirectory, used, pack);
				if (icon != null)
				{
					pack.Icons.Add(icon);
				}
			}

			foreach (var name in entries.Keys)
			{
				if (!used.Contains(name))
				{
					NoteIgnored(pack, name);
				}
			}
		}

		private MapIconPackIcon? BuildIcon(string code, List<ManifestRow> rows, Dictionary<string, ZipArchiveEntry> entries, string manifestDirectory, HashSet<string> used, MapIconPack pack)
		{
			string Reject(string message)
			{
				pack.Rejected.Add(new MapIconPackIssue(code, message));
				return message;
			}

			var first = rows[0];
			if (first.Name.Length == 0 || first.Name.Length > MaxNameLength)
			{
				Reject($"The name must be 1 to {MaxNameLength} characters.");
				return null;
			}
			if (rows.Any(r => r.Name != first.Name || r.Section != first.Section))
			{
				Reject("Its rows disagree on the name or section.");
				return null;
			}
			if (!Categories.TryGetValue(first.Section, out var categoryId))
			{
				Reject($"Unknown section '{first.Section}'.");
				return null;
			}

			var files = new List<MapIconPackFile>(Colors.Length);
			foreach (var (colorName, colorId) in Colors)
			{
				var colorRows = rows.Where(r => string.Equals(r.Color, colorName, StringComparison.OrdinalIgnoreCase)).ToList();
				if (colorRows.Count != 1)
				{
					Reject(colorRows.Count == 0 ? $"The {colorName} file is missing from the manifest." : $"The {colorName} file is listed {colorRows.Count} times.");
					return null;
				}
				var row = colorRows[0];

				var svgEntry = Resolve(row.Svg, manifestDirectory, entries, out var svgName, out var svgProblem);
				if (svgEntry == null)
				{
					Reject($"{colorName}: {svgProblem}");
					return null;
				}
				used.Add(svgName!);
				var svgBytes = ReadBounded(svgEntry, SvgIconSanitizer.MaxBytes);
				if (svgBytes == null)
				{
					Reject($"{colorName}: the SVG is larger than {SvgIconSanitizer.MaxBytes} bytes.");
					return null;
				}
				var cleaned = mSanitizer.Sanitize(svgBytes);
				if (!cleaned.IsValid)
				{
					Reject($"{colorName}: {string.Join(" ", cleaned.Errors.Take(3))}");
					return null;
				}
				if (cleaned.Removed.Count > 0)
				{
					pack.Warnings.Add(new MapIconPackIssue(code, $"{colorName}: the cleaner removed {cleaned.Removed.Count} item(s): {string.Join("; ", cleaned.Removed.Take(3))}."));
				}

				byte[]? preview = null;
				string? previewKey = null;
				if (row.Png.Length > 0)
				{
					var pngEntry = Resolve(row.Png, manifestDirectory, entries, out var pngName, out var pngProblem);
					if (pngEntry == null)
					{
						pack.Warnings.Add(new MapIconPackIssue(code, $"{colorName}: no preview, {pngProblem}"));
					}
					else
					{
						used.Add(pngName!);
						preview = ReadBounded(pngEntry, MaxPngBytes);
						if (preview == null || preview.Length < 24 || !preview.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
						{
							pack.Warnings.Add(new MapIconPackIssue(code, $"{colorName}: no preview, the file is not a PNG of at most {MaxPngBytes} bytes."));
							preview = null;
						}
						else
						{
							previewKey = MapIconFileKey.For(preview, "png");
						}
					}
				}

				var original = row.OriginalFile.Length == 0 ? null : row.OriginalFile.Length > MaxOriginalFileNameLength ? row.OriginalFile[..MaxOriginalFileNameLength] : row.OriginalFile;
				files.Add(new MapIconPackFile(colorId, cleaned.Content, cleaned.FileKey, original, preview, previewKey));
			}

			return new MapIconPackIcon(code, first.Name, categoryId, files);
		}

		/// <summary>The entry a manifest path points to, or null with the reason. A path that leaves the manifest's folder is never followed.</summary>
		private static ZipArchiveEntry? Resolve(string path, string manifestDirectory, Dictionary<string, ZipArchiveEntry> entries, out string? name, out string? problem)
		{
			name = null;
			problem = null;
			if (path.Length == 0)
			{
				problem = "the manifest has no path for it.";
				return null;
			}
			var normalized = Normalize(manifestDirectory + path.Replace('\\', '/'));
			if (normalized == null || !normalized.StartsWith(manifestDirectory, StringComparison.Ordinal))
			{
				problem = $"the path '{path}' is not allowed.";
				return null;
			}
			if (!entries.TryGetValue(normalized, out var entry))
			{
				problem = $"'{path}' is not in the zip.";
				return null;
			}
			name = normalized;
			return entry;
		}

		/// <summary>The entry name with '/' separators, or null when it is not a plain relative path inside the zip (absolute, drive, '..', '.', empty or control characters).</summary>
		private static string? Normalize(string name)
		{
			var path = name.Replace('\\', '/');
			if (path.Length == 0 || path[0] == '/' || path.Any(c => c == ':' || char.IsControl(c)))
			{
				return null;
			}
			var segments = path.Split('/');
			return segments.Any(s => s.Length == 0 || s == "." || s == "..") ? null : path;
		}

		private static string? FindManifest(IEnumerable<string> names, out string? problem)
		{
			problem = null;
			var candidates = names
				.Where(n => string.Equals(n.Split('/')[^1], "index.csv", StringComparison.OrdinalIgnoreCase))
				.OrderBy(n => n.Count(c => c == '/'))
				.ToList();
			if (candidates.Count == 0)
			{
				problem = "The zip has no index.csv.";
				return null;
			}
			if (candidates.Count > 1 && candidates[0].Count(c => c == '/') == candidates[1].Count(c => c == '/'))
			{
				problem = "The zip has more than one index.csv at the same level.";
				return null;
			}
			return candidates[0];
		}

		/// <summary>Reads an entry, giving up (null) at <paramref name="max"/> bytes however large the zip says it is.</summary>
		private static byte[]? ReadBounded(ZipArchiveEntry entry, int max)
		{
			if (entry.Length > max)
			{
				return null;
			}
			using var source = entry.Open();
			using var buffer = new MemoryStream((int)Math.Min(entry.Length, max));
			var chunk = new byte[81920];
			var total = 0;
			int read;
			while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
			{
				total += read;
				if (total > max)
				{
					return null;
				}
				buffer.Write(chunk, 0, read);
			}
			return buffer.ToArray();
		}

		/// <summary>Entry count and central directory size from the zip's end record; false when there is none. 0xFFFF / 0xFFFFFFFF (zip64) come back as too big.</summary>
		private static bool TryReadEndRecord(Stream stream, out int entries, out long directoryBytes)
		{
			entries = 0;
			directoryBytes = 0;
			const int endRecordLength = 22;
			if (stream.Length < endRecordLength)
			{
				return false;
			}
			var tail = (int)Math.Min(stream.Length, endRecordLength + ushort.MaxValue);
			var buffer = new byte[tail];
			stream.Seek(-tail, SeekOrigin.End);
			stream.ReadExactly(buffer);
			for (var i = tail - endRecordLength; i >= 0; i--)
			{
				if (buffer[i] == 0x50 && buffer[i + 1] == 0x4B && buffer[i + 2] == 0x05 && buffer[i + 3] == 0x06)
				{
					entries = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(i + 10));
					directoryBytes = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(i + 12));
					return true;
				}
			}
			return false;
		}

		private static void NoteIgnored(MapIconPack pack, string name)
		{
			pack.IgnoredCount++;
			if (pack.Ignored.Count < MaxIgnoredListed)
			{
				pack.Ignored.Add(name);
			}
		}

		private static MapIconPack Refuse(MapIconPack pack, string message)
		{
			pack.Error = message;
			return pack;
		}

		private sealed record ManifestRow(int RowNumber, string Name, string Section, string OriginalFile, string Color, string Svg, string Png);
	}
}
