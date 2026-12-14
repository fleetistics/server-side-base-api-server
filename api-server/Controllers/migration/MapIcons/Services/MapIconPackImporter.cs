using System.Text.Json;
using db_model.MapIcons;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	/// <summary>What an import did, or with <see cref="DryRun"/> would do.</summary>
	public sealed class MapIconImportResult
	{
		public bool DryRun { get; set; }

		/// <summary>Set when the whole pack was refused (see <see cref="MapIconPack.Error"/>); nothing was imported.</summary>
		public string? Error { get; set; }

		public int IconsInPack { get; set; }

		/// <summary>Codes of icons that did not exist and were (or would be) created with their four colours.</summary>
		public List<string> Created { get; } = [];

		/// <summary>Codes of existing icons where at least one colour file changed or was missing.</summary>
		public List<string> Replaced { get; } = [];

		/// <summary>Existing icons that already match the pack exactly.</summary>
		public int Unchanged { get; set; }

		public List<MapIconPackIssue> Rejected { get; } = [];
		public List<MapIconPackIssue> Warnings { get; } = [];

		/// <summary>The first names of zip entries no manifest row used; <see cref="IgnoredCount"/> is how many there were.</summary>
		public List<string> Ignored { get; } = [];

		public int IgnoredCount { get; set; }
	}

	public interface IMapIconPackImporter
	{
		/// <summary>
		/// Imports an icon pack (companyMapIcons_spec.md section 6.4). Idempotent by icon code: an icon that exists is not touched except for
		/// colours whose cleaned file differs from the pack's, which are replaced. A dry run reads and checks the pack and compares it with the
		/// library but writes nothing, not even files. Throws <see cref="MapIconStorageNotConfiguredException"/> when the file folder is not
		/// configured (a dry run does not need it).
		/// </summary>
		Task<MapIconImportResult> ImportAsync(Stream zip, bool dryRun, int? userId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Reads the pack with <see cref="MapIconPackReader"/>, stores the cleaned files under their hash names and creates or updates the
	/// <c>map_icon</c> and <c>map_icon_file</c> rows. The files and the rows change together or not at all: files are written first inside the
	/// database transaction, so a failure rolls the rows back, and a file left without a row is harmless (its name is its content).
	/// </summary>
	public sealed class MapIconPackImporter : IMapIconPackImporter
	{
		private readonly IRepository mRepository;
		private readonly ISvgIconSanitizer mSanitizer;
		private readonly IMapIconFileStore mStore;
		private readonly TimeProvider mTime;

		public MapIconPackImporter(IRepository repository, ISvgIconSanitizer sanitizer, IMapIconFileStore store, TimeProvider time)
		{
			mRepository = repository;
			mSanitizer = sanitizer;
			mStore = store;
			mTime = time;
		}

		public async Task<MapIconImportResult> ImportAsync(Stream zip, bool dryRun, int? userId, CancellationToken cancellationToken)
		{
			var pack = new MapIconPackReader(mSanitizer).Read(zip, cancellationToken);
			var result = new MapIconImportResult { DryRun = dryRun, Error = pack.Error, IconsInPack = pack.IconsInManifest };
			if (pack.Error != null)
			{
				return result;
			}
			result.Rejected.AddRange(pack.Rejected);
			result.Warnings.AddRange(pack.Warnings);
			result.Ignored.AddRange(pack.Ignored);
			result.IgnoredCount = pack.IgnoredCount;

			if (dryRun)
			{
				var snapshot = await LoadAsync(pack, tracking: false, cancellationToken);
				Plan(pack, snapshot, result);
				return result;
			}

			var db = mRepository.DbContext;
			MapIconImportResult? done = null;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				// The strategy may run this block again after a transient failure, so it starts from a clean tracker and a clean result.
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var attempt = CopyOf(result);

				var existing = await LoadAsync(pack, tracking: true, cancellationToken);
				var plan = Plan(pack, existing, attempt);
				if (plan.Count == 0)
				{
					done = attempt;
					return;
				}

				var now = mTime.GetUtcNow().UtcDateTime;
				foreach (var item in plan)
				{
					foreach (var file in item.Files)
					{
						await mStore.PutAsync(file.SvgKey, file.Svg, cancellationToken);
						if (file.Preview != null)
						{
							await mStore.PutAsync(file.PreviewKey!, file.Preview, cancellationToken);
						}
					}
				}

				var added = new List<(MapIconPackIcon Icon, MapIcon Row)>();
				foreach (var item in plan.Where(p => p.Existing == null))
				{
					var row = new MapIcon
					{
						Code = item.Pack.Code,
						Name = item.Pack.Name,
						CategoryId = item.Pack.CategoryId,
						StatusId = MapIconStatus.Active,
						CreationDate = now,
					};
					mRepository.Create(row);
					added.Add((item.Pack, row));
				}
				if (added.Count > 0)
				{
					await mRepository.SaveAsync(cancellationToken);   // gives the new icons their ids
				}

				foreach (var (icon, row) in added)
				{
					foreach (var file in icon.Files)
					{
						mRepository.Create(NewFile(row.Id, file, now, userId));
					}
				}
				foreach (var item in plan.Where(p => p.Existing != null))
				{
					var svgChanged = false;
					foreach (var file in item.Files)
					{
						var row = item.ExistingFiles.FirstOrDefault(f => f.ColorId == file.ColorId);
						if (row == null)
						{
							mRepository.Create(NewFile(item.Existing!.Id, file, now, userId));
							svgChanged = true;
							continue;
						}
						if (row.FileKey != file.SvgKey)
						{
							row.FileKey = file.SvgKey;
							row.Version++;
							row.UploadDate = now;
							row.UploadedByUserId = userId;
							svgChanged = true;
						}
						row.OriginalFileName = file.OriginalFileName ?? row.OriginalFileName;
						row.PreviewKey = file.PreviewKey ?? row.PreviewKey;
						// The pack is the library's source of truth: whatever it holds is now what "reset to library" goes back to.
						row.LibraryFileKey = file.SvgKey;
						row.LibraryPreviewKey = file.PreviewKey ?? row.LibraryPreviewKey;
						row.LibraryOriginalFileName = file.OriginalFileName ?? row.LibraryOriginalFileName;
					}
					if (svgChanged)
					{
						item.Existing!.EditedDate = now;
					}
				}

				mRepository.Create(new MapIconChangeLog
				{
					CreationDate = now,
					UserId = userId,
					ActionId = MapIconChangeAction.ImportPack,
					Details = JsonSerializer.Serialize(new { created = attempt.Created.Count, replaced = attempt.Replaced.Count, unchanged = attempt.Unchanged, rejected = attempt.Rejected.Count }),
				});
				await mRepository.SaveAsync(cancellationToken);
				await MapIconConfigVersions.BumpAsync(db, null, cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				done = attempt;
			});
			return done!;
		}

		private static MapIconFile NewFile(int iconId, MapIconPackFile file, DateTime now, int? userId) => new()
		{
			IconId = iconId,
			ColorId = file.ColorId,
			FileKey = file.SvgKey,
			OriginalFileName = file.OriginalFileName,
			PreviewKey = file.PreviewKey,
			LibraryFileKey = file.SvgKey,
			LibraryPreviewKey = file.PreviewKey,
			LibraryOriginalFileName = file.OriginalFileName,
			Version = 1,
			UploadDate = now,
			UploadedByUserId = userId,
		};

		/// <summary>The icons of the library whose code is in the pack, with their colour files.</summary>
		private async Task<Snapshot> LoadAsync(MapIconPack pack, bool tracking, CancellationToken cancellationToken)
		{
			var codes = pack.Icons.Select(i => i.Code).ToList();
			var icons = mRepository.GetQueryable<MapIcon>(i => codes.Contains(i.Code));
			var iconRows = await (tracking ? icons : icons.AsNoTracking()).ToListAsync(cancellationToken);
			var ids = iconRows.Select(i => i.Id).ToList();
			var files = mRepository.GetQueryable<MapIconFile>(f => ids.Contains(f.IconId));
			var fileRows = await (tracking ? files : files.AsNoTracking()).ToListAsync(cancellationToken);
			return new Snapshot(iconRows.ToDictionary(i => i.Code, StringComparer.Ordinal), fileRows.ToLookup(f => f.IconId));
		}

		/// <summary>Sorts the pack's icons into created, replaced and unchanged, fills <paramref name="result"/> and returns the ones that need writing.</summary>
		private static List<PlanItem> Plan(MapIconPack pack, Snapshot snapshot, MapIconImportResult result)
		{
			var plan = new List<PlanItem>();
			foreach (var icon in pack.Icons)
			{
				if (!snapshot.Icons.TryGetValue(icon.Code, out var existing))
				{
					result.Created.Add(icon.Code);
					plan.Add(new PlanItem(icon, null, [], icon.Files));
					continue;
				}

				var existingFiles = snapshot.Files[existing.Id].ToList();
				var changed = icon.Files.Where(f =>
				{
					var row = existingFiles.FirstOrDefault(x => x.ColorId == f.ColorId);
					return row == null || row.FileKey != f.SvgKey || (f.PreviewKey != null && row.PreviewKey != f.PreviewKey);
				}).ToList();

				if (existing.Name != icon.Name || existing.CategoryId != icon.CategoryId)
				{
					result.Warnings.Add(new MapIconPackIssue(icon.Code, "The library has a different name or category than the pack; it was left as it is."));
				}
				if (changed.Count == 0)
				{
					result.Unchanged++;
					continue;
				}
				result.Replaced.Add(icon.Code);
				plan.Add(new PlanItem(icon, existing, existingFiles, changed));
			}
			return plan;
		}

		private static MapIconImportResult CopyOf(MapIconImportResult source)
		{
			var copy = new MapIconImportResult { DryRun = source.DryRun, Error = source.Error, IconsInPack = source.IconsInPack, IgnoredCount = source.IgnoredCount };
			copy.Rejected.AddRange(source.Rejected);
			copy.Warnings.AddRange(source.Warnings);
			copy.Ignored.AddRange(source.Ignored);
			return copy;
		}

		private sealed record Snapshot(Dictionary<string, MapIcon> Icons, ILookup<int, MapIconFile> Files);

		/// <param name="Files">The pack's files that must be written: all four for a new icon, the changed or missing ones for an existing icon.</param>
		private sealed record PlanItem(MapIconPackIcon Pack, MapIcon? Existing, List<MapIconFile> ExistingFiles, IReadOnlyList<MapIconPackFile> Files);
	}
}
