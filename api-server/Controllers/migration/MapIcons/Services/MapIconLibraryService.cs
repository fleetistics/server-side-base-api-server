using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using db_model.MapIcons;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	/// <summary>Why a library operation did not simply succeed. The member name is the error code the clients branch on.</summary>
	public enum MapIconOutcome
	{
		Done,
		/// <summary>The caller is not a portal owner.</summary>
		NotAllowed,
		/// <summary>No such icon.</summary>
		NotFound,
		/// <summary>No such colour key.</summary>
		ColorNotFound,
		/// <summary>The input is not valid; <see cref="MapIconResult{T}.Errors"/> says which field.</summary>
		Invalid,
		/// <summary>Another icon of the category already has that name.</summary>
		NameTaken,
		/// <summary>The library changed under the operation (a code taken at the same moment); try again.</summary>
		Conflict,
		/// <summary>The whole pack was refused (not a zip, no manifest, over a limit).</summary>
		PackRefused,
		/// <summary>The icon file folder is not configured.</summary>
		StorageUnavailable,
	}

	public sealed record MapIconResult<T>(MapIconOutcome Outcome, T? Value = default, string? Message = null, IDictionary<string, string[]>? Errors = null)
	{
		public static MapIconResult<T> Ok(T value) => new(MapIconOutcome.Done, value);
		public static MapIconResult<T> Fail(MapIconOutcome outcome, string? message = null) => new(outcome, default, message);
		public static MapIconResult<T> Fields(IDictionary<string, string[]> errors) => new(MapIconOutcome.Invalid, default, null, errors);
	}

	/// <summary>A stored icon file for download: the stream (the caller disposes it) and the name to save it under.</summary>
	public sealed record MapIconDownload(Stream Content, string FileName);

	public interface IMapIconLibraryService
	{
		/// <summary>The fixed lists of colours, categories, kinds and states. Open to every signed-in user.</summary>
		Task<MapIconCatalogDto> GetCatalogAsync(CancellationToken cancellationToken);

		/// <summary>Portal owners only (<c>NotAllowed</c> otherwise). Hidden icons are left out unless <paramref name="includeHidden"/>.</summary>
		Task<MapIconResult<MapIconListDto>> ListAsync(int userId, bool includeHidden, CancellationToken cancellationToken);

		/// <summary>Portal owners only. <c>NotFound</c> when there is no such icon.</summary>
		Task<MapIconResult<MapIconDto>> GetAsync(int userId, int iconId, CancellationToken cancellationToken);

		/// <summary>
		/// Portal owners only. Creates an uploaded icon from four SVGs, each cleaned first. <c>Invalid</c> (with the field) for a blank name, an unknown
		/// category or a file the sanitizer refuses, <c>NameTaken</c> when the category already has that name (any letter case),
		/// <c>StorageUnavailable</c> when files cannot be stored.
		/// </summary>
		Task<MapIconResult<MapIconDto>> CreateAsync(int userId, MapIconCreateRequest request, CancellationToken cancellationToken);

		/// <summary>
		/// Portal owners only. Changes name, category, tags or visibility; the fields not sent stay as they are, and nothing is written when nothing
		/// changes. <c>NameTaken</c> when the new name or category puts it beside an icon of the same name.
		/// </summary>
		Task<MapIconResult<MapIconDto>> PatchAsync(int userId, int iconId, MapIconPatchDto patch, CancellationToken cancellationToken);

		/// <summary>
		/// Portal owners only. Replaces one colour of an icon with a new SVG: the file version goes up, the preview is cleared and the platform
		/// configuration version is bumped so maps load the new file. Sending the same drawing again changes nothing.
		/// </summary>
		Task<MapIconResult<MapIconDto>> ReplaceFileAsync(int userId, int iconId, string colorKey, IFormFile file, CancellationToken cancellationToken);

		/// <summary>
		/// Portal owners only. Puts every colour file of the icon that was replaced back to the one the library brought in (a pack import or the icon's creation),
		/// writes one change log entry per colour and bumps the configuration version. A colour that was never replaced, or whose original is not known, is left as it
		/// is. The icon's "edited" mark is cleared; a rename or a tag change is not undone. Nothing to reset is not an error: the icon comes back unchanged.
		/// <c>Conflict</c> when an original file is no longer in the icon folder.
		/// </summary>
		Task<MapIconResult<MapIconDto>> ResetFilesAsync(int userId, int iconId, CancellationToken cancellationToken);

		/// <summary>Portal owners only. The stored (cleaned) SVG of one colour. <c>NotFound</c> when the icon has no such file in storage.</summary>
		Task<MapIconResult<MapIconDownload>> GetDownloadAsync(int userId, int iconId, string colorKey, CancellationToken cancellationToken);

		/// <summary>Portal owners only. Imports an icon pack zip, or with <paramref name="dryRun"/> only says what would happen.</summary>
		Task<MapIconResult<ImportMapIconsResponseData>> ImportAsync(int userId, IFormFile pack, bool dryRun, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The icon library (companyMapIcons_spec.md section 6.4): icons and their four colour files. Every file is cleaned by the sanitizer and stored
	/// under its content hash before the database rows that name it are written, so a row never points at a missing file.
	/// </summary>
	public sealed partial class MapIconLibraryService : IMapIconLibraryService
	{
		private readonly IRepository mRepository;
		private readonly IMapIconPortalOwner mOwner;
		private readonly ISvgIconSanitizer mSanitizer;
		private readonly IMapIconFileStore mStore;
		private readonly IMapIconPackImporter mImporter;
		private readonly MapIconFileUrls mUrls;
		private readonly TimeProvider mTime;

		public MapIconLibraryService(IRepository repository, IMapIconPortalOwner owner, ISvgIconSanitizer sanitizer, IMapIconFileStore store, IMapIconPackImporter importer, MapIconFileUrls urls, TimeProvider time)
		{
			mRepository = repository;
			mOwner = owner;
			mSanitizer = sanitizer;
			mStore = store;
			mImporter = importer;
			mUrls = urls;
			mTime = time;
		}

		public async Task<MapIconCatalogDto> GetCatalogAsync(CancellationToken cancellationToken)
		{
			var colors = await mRepository.GetQueryable<MapIconColor>().AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(cancellationToken);
			var categories = await mRepository.GetQueryable<MapIconCategory>().AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync(cancellationToken);
			var kinds = await mRepository.GetQueryable<MapIconKind>().AsNoTracking().OrderBy(x => x.CategoryId).ThenBy(x => x.SortOrder).ToListAsync(cancellationToken);
			var states = await mRepository.GetQueryable<MapIconState>().AsNoTracking().OrderBy(x => x.CategoryId).ThenBy(x => x.SortOrder).ToListAsync(cancellationToken);
			return new MapIconCatalogDto
			{
				Colors = colors.Select(x => new MapIconColorDto(x)).ToList(),
				Categories = categories.Select(x => new MapIconCategoryDto(x)).ToList(),
				Kinds = kinds.Select(x => new MapIconKindDto(x)).ToList(),
				States = states.Select(x => new MapIconStateDto(x)).ToList(),
			};
		}

		public async Task<MapIconResult<MapIconListDto>> ListAsync(int userId, bool includeHidden, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconListDto>.Fail(MapIconOutcome.NotAllowed);
			}
			// By the category's own order (Weather, Assets, ...), not its id; there are five categories, so the sort is done here.
			var categoryOrder = await mRepository.GetQueryable<MapIconCategory>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.SortOrder, cancellationToken);
			var icons = (await mRepository.GetQueryable<MapIcon>(i => includeHidden || i.StatusId == MapIconStatus.Active)
					.AsNoTracking()
					.ToListAsync(cancellationToken))
				.OrderBy(i => categoryOrder.GetValueOrDefault(i.CategoryId)).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Code, StringComparer.Ordinal)
				.ToList();
			var edited = await mRepository.GetQueryable<MapIcon>(i => i.EditedDate != null).CountAsync(cancellationToken);
			return MapIconResult<MapIconListDto>.Ok(new MapIconListDto { Icons = await ToDtosAsync(icons, cancellationToken), EditedCount = edited });
		}

		public async Task<MapIconResult<MapIconDto>> GetAsync(int userId, int iconId, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotAllowed);
			}
			var dto = await LoadDtoAsync(iconId, cancellationToken);
			return dto == null ? MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotFound) : MapIconResult<MapIconDto>.Ok(dto);
		}

		public async Task<MapIconResult<MapIconDto>> CreateAsync(int userId, MapIconCreateRequest request, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotAllowed);
			}

			var errors = new Dictionary<string, string[]>();
			var name = request.Name.Trim();
			if (name.Length == 0)
			{
				errors[nameof(request.Name)] = ["Name cannot be empty."];
			}
			if (!await mRepository.GetQueryable<MapIconCategory>(c => c.Id == request.CategoryId).AnyAsync(cancellationToken))
			{
				errors[nameof(request.CategoryId)] = ["There is no such category."];
			}

			var colors = await mRepository.GetQueryable<MapIconColor>().AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(cancellationToken);
			var cleaned = new List<CleanedFile>();
			foreach (var color in colors)
			{
				var (field, file) = color.Id switch
				{
					MapIconColor.Blue => (nameof(request.FileBlue), request.FileBlue),
					MapIconColor.Orange => (nameof(request.FileOrange), request.FileOrange),
					MapIconColor.Red => (nameof(request.FileRed), request.FileRed),
					MapIconColor.Black => (nameof(request.FileBlack), request.FileBlack),
					_ => throw new InvalidOperationException($"Colour {color.Id} has no upload field."),
				};
				var (clean, fileErrors) = await ReadAndCleanAsync(file, color, cancellationToken);
				if (clean == null)
				{
					errors[field] = fileErrors;
				}
				else
				{
					cleaned.Add(clean);
				}
			}
			if (errors.Count > 0)
			{
				return MapIconResult<MapIconDto>.Fields(errors);
			}

			if (await NameTakenAsync(request.CategoryId, name, exceptIconId: null, cancellationToken))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NameTaken);
			}
			if (!await TryStoreAsync(cleaned, cancellationToken))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.StorageUnavailable);
			}

			var tags = NormalizeTags(request.Tags);
			var now = mTime.GetUtcNow().UtcDateTime;
			MapIconResult<int> created;
			try
			{
				created = await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					// Looked at again inside the transaction: another request may have taken the name since.
					if (await NameTakenAsync(request.CategoryId, name, exceptIconId: null, token))
					{
						return MapIconResult<int>.Fail(MapIconOutcome.NameTaken);
					}
					var icon = new MapIcon
					{
						Code = await NextCodeAsync(name, token),
						Name = name,
						CategoryId = request.CategoryId,
						Tags = tags,
						StatusId = MapIconStatus.Active,
						CreationDate = now,
					};
					mRepository.Create(icon);
					await mRepository.SaveAsync(token);   // gives the icon its id

					foreach (var file in cleaned)
					{
						mRepository.Create(new MapIconFile
						{
							IconId = icon.Id,
							ColorId = file.Color.Id,
							FileKey = file.Svg.FileKey,
							OriginalFileName = file.OriginalFileName,
							LibraryFileKey = file.Svg.FileKey,
							LibraryOriginalFileName = file.OriginalFileName,
							Version = 1,
							UploadDate = now,
							UploadedByUserId = userId,
						});
					}
					mRepository.Create(new MapIconChangeLog
					{
						CreationDate = now,
						UserId = userId,
						ActionId = MapIconChangeAction.IconCreated,
						IconId = icon.Id,
						Details = JsonSerializer.Serialize(new { code = icon.Code, name }),
					});
					await mRepository.SaveAsync(token);
					// No configuration version change: a new icon is drawn by nobody until it is assigned.
					return MapIconResult<int>.Ok(icon.Id);
				}, cancellationToken);
			}
			catch (DbUpdateException)
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.Conflict);
			}

			return created.Outcome != MapIconOutcome.Done
				? MapIconResult<MapIconDto>.Fail(created.Outcome, created.Message)
				: MapIconResult<MapIconDto>.Ok((await LoadDtoAsync(created.Value, cancellationToken))!);
		}

		public async Task<MapIconResult<MapIconDto>> PatchAsync(int userId, int iconId, MapIconPatchDto patch, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotAllowed);
			}

			var errors = new Dictionary<string, string[]>();
			if (patch.CategoryId.IsSet && !await mRepository.GetQueryable<MapIconCategory>(c => c.Id == patch.CategoryId.Value).AnyAsync(cancellationToken))
			{
				errors[nameof(patch.CategoryId)] = ["There is no such category."];
			}
			if (patch.StatusId.IsSet && patch.StatusId.Value != MapIconStatus.Active && patch.StatusId.Value != MapIconStatus.Hidden)
			{
				errors[nameof(patch.StatusId)] = ["Status must be 1 (active) or 2 (hidden)."];
			}
			if (errors.Count > 0)
			{
				return MapIconResult<MapIconDto>.Fields(errors);
			}

			var now = mTime.GetUtcNow().UtcDateTime;
			MapIconResult<int> done;
			try
			{
				done = await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					var icon = await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).FirstOrDefaultAsync(token);
					if (icon == null)
					{
						return MapIconResult<int>.Fail(MapIconOutcome.NotFound);
					}

					var name = patch.Name.IsSet ? patch.Name.Value!.Trim() : icon.Name;
					var categoryId = patch.CategoryId.IsSet ? patch.CategoryId.Value : icon.CategoryId;
					var tags = patch.Tags.IsSet ? NormalizeTags(patch.Tags.Value) : icon.Tags;
					var statusId = patch.StatusId.IsSet ? patch.StatusId.Value : icon.StatusId;

					var renamed = !string.Equals(name, icon.Name, StringComparison.Ordinal);
					var moved = categoryId != icon.CategoryId;
					if ((renamed || moved) && await NameTakenAsync(categoryId, name, exceptIconId: iconId, token))
					{
						return MapIconResult<int>.Fail(MapIconOutcome.NameTaken);
					}

					var changes = new List<(short Action, string From, string To)>();
					if (renamed) changes.Add((MapIconChangeAction.Renamed, icon.Name, name));
					if (!string.Equals(tags, icon.Tags, StringComparison.Ordinal)) changes.Add((MapIconChangeAction.Retagged, icon.Tags, tags));
					if (moved) changes.Add((MapIconChangeAction.MovedCategory, icon.CategoryId.ToString(), categoryId.ToString()));
					if (statusId != icon.StatusId) changes.Add((statusId == MapIconStatus.Hidden ? MapIconChangeAction.Hidden : MapIconChangeAction.Unhidden, icon.StatusId.ToString(), statusId.ToString()));
					if (changes.Count == 0)
					{
						return MapIconResult<int>.Ok(icon.Id);
					}

					icon.Name = name;
					icon.CategoryId = categoryId;
					icon.Tags = tags;
					icon.StatusId = statusId;
					icon.EditedDate = now;
					foreach (var (action, from, to) in changes)
					{
						mRepository.Create(new MapIconChangeLog
						{
							CreationDate = now,
							UserId = userId,
							ActionId = action,
							IconId = icon.Id,
							Details = JsonSerializer.Serialize(new { from, to }),
						});
					}
					await mRepository.SaveAsync(token);
					// A name, category, tag or visibility change does not change what any company draws, so the configuration version stays.
					return MapIconResult<int>.Ok(icon.Id);
				}, cancellationToken);
			}
			catch (DbUpdateException)
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.Conflict);
			}

			return done.Outcome != MapIconOutcome.Done
				? MapIconResult<MapIconDto>.Fail(done.Outcome, done.Message)
				: MapIconResult<MapIconDto>.Ok((await LoadDtoAsync(done.Value, cancellationToken))!);
		}

		public async Task<MapIconResult<MapIconDto>> ReplaceFileAsync(int userId, int iconId, string colorKey, IFormFile file, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotAllowed);
			}
			var color = await mRepository.GetQueryable<MapIconColor>(c => c.Key == colorKey).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (color == null)
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.ColorNotFound);
			}
			if (!await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).AnyAsync(cancellationToken))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotFound);
			}

			var (clean, fileErrors) = await ReadAndCleanAsync(file, color, cancellationToken);
			if (clean == null)
			{
				return MapIconResult<MapIconDto>.Fields(new Dictionary<string, string[]> { [nameof(MapIconFileUploadRequest.File)] = fileErrors });
			}
			if (!await TryStoreAsync([clean], cancellationToken))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.StorageUnavailable);
			}

			var now = mTime.GetUtcNow().UtcDateTime;
			MapIconResult<int> done;
			try
			{
				done = await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					var icon = await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).FirstOrDefaultAsync(token);
					if (icon == null)
					{
						return MapIconResult<int>.Fail(MapIconOutcome.NotFound);
					}
					var row = await mRepository.GetQueryable<MapIconFile>(f => f.IconId == iconId && f.ColorId == color.Id).FirstOrDefaultAsync(token);
					if (row != null && row.FileKey == clean.Svg.FileKey)
					{
						return MapIconResult<int>.Ok(iconId);   // the same drawing again: nothing to change, nothing to bump
					}

					string? oldKey = row?.FileKey;
					if (row == null)
					{
						row = new MapIconFile { IconId = iconId, ColorId = color.Id, Version = 0 };
						mRepository.Create(row);
					}
					row.FileKey = clean.Svg.FileKey;
					row.PreviewKey = null;   // the preview showed the old drawing
					row.Version++;
					row.OriginalFileName = clean.OriginalFileName ?? row.OriginalFileName;
					row.UploadDate = now;
					row.UploadedByUserId = userId;
					icon.EditedDate = now;
					mRepository.Create(new MapIconChangeLog
					{
						CreationDate = now,
						UserId = userId,
						ActionId = MapIconChangeAction.FileReplaced,
						IconId = iconId,
						ColorId = color.Id,
						Details = JsonSerializer.Serialize(new { from = oldKey, to = clean.Svg.FileKey }),
					});
					await mRepository.SaveAsync(token);
					await MapIconConfigVersions.BumpAsync(mRepository.DbContext, null, token);   // maps load the new file
					return MapIconResult<int>.Ok(iconId);
				}, cancellationToken);
			}
			catch (DbUpdateException)
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.Conflict);
			}

			return done.Outcome != MapIconOutcome.Done
				? MapIconResult<MapIconDto>.Fail(done.Outcome, done.Message)
				: MapIconResult<MapIconDto>.Ok((await LoadDtoAsync(done.Value, cancellationToken))!);
		}

		public async Task<MapIconResult<MapIconDto>> ResetFilesAsync(int userId, int iconId, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotAllowed);
			}
			if (!await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).AnyAsync(cancellationToken))
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.NotFound);
			}

			// Which colours went away from the library's file. A colour without a recorded original cannot be reset and is left alone.
			var replaced = await mRepository.GetQueryable<MapIconFile>(f => f.IconId == iconId && f.LibraryFileKey != null && f.LibraryFileKey != f.FileKey)
				.AsNoTracking().ToListAsync(cancellationToken);
			if (replaced.Count == 0)
			{
				return MapIconResult<MapIconDto>.Ok((await LoadDtoAsync(iconId, cancellationToken))!);
			}
			try
			{
				// A row must never point at a missing file: the originals are looked for before anything is changed.
				foreach (var row in replaced)
				{
					if (!await mStore.ExistsAsync(row.LibraryFileKey!, cancellationToken))
					{
						return MapIconResult<MapIconDto>.Fail(MapIconOutcome.Conflict, "The library file of one colour is no longer stored, so the icon cannot be reset.");
					}
				}
			}
			catch (MapIconStorageNotConfiguredException)
			{
				return MapIconResult<MapIconDto>.Fail(MapIconOutcome.StorageUnavailable);
			}

			var now = mTime.GetUtcNow().UtcDateTime;
			var done = await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
			{
				var icon = await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).FirstOrDefaultAsync(token);
				if (icon == null)
				{
					return MapIconResult<int>.Fail(MapIconOutcome.NotFound);
				}
				// Read again inside the transaction: another request may have replaced or reset a file since.
				var rows = await mRepository.GetQueryable<MapIconFile>(f => f.IconId == iconId && f.LibraryFileKey != null && f.LibraryFileKey != f.FileKey).ToListAsync(token);
				foreach (var row in rows)
				{
					var from = row.FileKey;
					row.FileKey = row.LibraryFileKey!;
					row.PreviewKey = row.LibraryPreviewKey;
					row.OriginalFileName = row.LibraryOriginalFileName;
					row.Version++;
					row.UploadDate = now;
					row.UploadedByUserId = userId;
					mRepository.Create(new MapIconChangeLog
					{
						CreationDate = now,
						UserId = userId,
						ActionId = MapIconChangeAction.FilesReset,
						IconId = iconId,
						ColorId = row.ColorId,
						Details = JsonSerializer.Serialize(new { from, to = row.FileKey }),
					});
				}
				if (rows.Count > 0)
				{
					icon.EditedDate = null;
					await mRepository.SaveAsync(token);
					await MapIconConfigVersions.BumpAsync(mRepository.DbContext, null, token);   // maps load the restored files
				}
				return MapIconResult<int>.Ok(iconId);
			}, cancellationToken);
			if (done.Outcome != MapIconOutcome.Done)
			{
				return MapIconResult<MapIconDto>.Fail(done.Outcome, done.Message);
			}
			return MapIconResult<MapIconDto>.Ok((await LoadDtoAsync(iconId, cancellationToken))!);
		}

		public async Task<MapIconResult<MapIconDownload>> GetDownloadAsync(int userId, int iconId, string colorKey, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<MapIconDownload>.Fail(MapIconOutcome.NotAllowed);
			}
			var color = await mRepository.GetQueryable<MapIconColor>(c => c.Key == colorKey).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (color == null)
			{
				return MapIconResult<MapIconDownload>.Fail(MapIconOutcome.ColorNotFound);
			}
			var icon = await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var file = icon == null ? null : await mRepository.GetQueryable<MapIconFile>(f => f.IconId == iconId && f.ColorId == color.Id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (icon == null || file == null)
			{
				return MapIconResult<MapIconDownload>.Fail(MapIconOutcome.NotFound);
			}
			Stream? content;
			try
			{
				content = await mStore.OpenReadAsync(file.FileKey, cancellationToken);
			}
			catch (MapIconStorageNotConfiguredException)
			{
				return MapIconResult<MapIconDownload>.Fail(MapIconOutcome.StorageUnavailable);
			}
			if (content == null)
			{
				return MapIconResult<MapIconDownload>.Fail(MapIconOutcome.NotFound, "The file of this icon is missing from storage.");
			}

			// What is stored is the cleaned drawing, not the uploaded bytes, so the name says which colour it is.
			var baseName = Path.GetFileNameWithoutExtension(file.OriginalFileName ?? "");
			if (string.IsNullOrWhiteSpace(baseName))
			{
				baseName = icon.Code;
			}
			return MapIconResult<MapIconDownload>.Ok(new MapIconDownload(content, $"{baseName}-{color.Key}.svg"));
		}

		public async Task<MapIconResult<ImportMapIconsResponseData>> ImportAsync(int userId, IFormFile pack, bool dryRun, CancellationToken cancellationToken)
		{
			if (!mOwner.IsPortalOwner(userId))
			{
				return MapIconResult<ImportMapIconsResponseData>.Fail(MapIconOutcome.NotAllowed);
			}
			if (pack.Length == 0)
			{
				return MapIconResult<ImportMapIconsResponseData>.Fields(new Dictionary<string, string[]> { [nameof(MapIconImportRequest.File)] = ["The file is empty."] });
			}

			MapIconImportResult result;
			try
			{
				await using var stream = pack.OpenReadStream();
				result = await mImporter.ImportAsync(stream, dryRun, userId, cancellationToken);
			}
			catch (MapIconStorageNotConfiguredException)
			{
				return MapIconResult<ImportMapIconsResponseData>.Fail(MapIconOutcome.StorageUnavailable);
			}
			return result.Error != null
				? MapIconResult<ImportMapIconsResponseData>.Fail(MapIconOutcome.PackRefused, result.Error)
				: MapIconResult<ImportMapIconsResponseData>.Ok(new ImportMapIconsResponseData(result));
		}

		// ---- helpers ------------------------------------------------------------------------------------------------------------

		private sealed record CleanedFile(MapIconColor Color, SvgSanitizeResult Svg, string? OriginalFileName);

		/// <summary>Reads an uploaded SVG (never more than the size limit, whatever it says it is) and cleans it; the errors are the sentences for the field.</summary>
		private async Task<(CleanedFile? File, string[] Errors)> ReadAndCleanAsync(IFormFile file, MapIconColor color, CancellationToken cancellationToken)
		{
			if (file.Length == 0)
			{
				return (null, ["The file is empty."]);
			}
			if (file.Length > SvgIconSanitizer.MaxBytes)
			{
				return (null, [$"The file is larger than {SvgIconSanitizer.MaxBytes} bytes."]);
			}
			using var buffer = new MemoryStream((int)file.Length);
			await using (var stream = file.OpenReadStream())
			{
				var chunk = new byte[81920];
				int read;
				while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
				{
					if (buffer.Length + read > SvgIconSanitizer.MaxBytes)
					{
						return (null, [$"The file is larger than {SvgIconSanitizer.MaxBytes} bytes."]);
					}
					buffer.Write(chunk, 0, read);
				}
			}
			var cleaned = mSanitizer.Sanitize(buffer.ToArray());
			return cleaned.IsValid
				? (new CleanedFile(color, cleaned, CleanFileName(file.FileName)), [])
				: (null, cleaned.Errors.Take(3).ToArray());
		}

		/// <summary>False when the icon folder is not configured.</summary>
		private async Task<bool> TryStoreAsync(IEnumerable<CleanedFile> files, CancellationToken cancellationToken)
		{
			try
			{
				foreach (var file in files)
				{
					await mStore.PutAsync(file.Svg.FileKey, file.Svg.Content, cancellationToken);
				}
				return true;
			}
			catch (MapIconStorageNotConfiguredException)
			{
				return false;
			}
		}

		/// <summary>Another icon of the category has this name. The column compares without regard to letter case.</summary>
		private Task<bool> NameTakenAsync(short categoryId, string name, int? exceptIconId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<MapIcon>(i => i.CategoryId == categoryId && i.Name == name && (exceptIconId == null || i.Id != exceptIconId)).AnyAsync(cancellationToken);

		/// <summary><c>up-</c> plus the name as a slug, with <c>-2</c>, <c>-3</c>... when the code is taken.</summary>
		private async Task<string> NextCodeAsync(string name, CancellationToken cancellationToken)
		{
			var slug = SlugPattern().Replace(name.ToLowerInvariant(), "-").Trim('-');
			if (slug.Length == 0)
			{
				slug = "icon";
			}
			if (slug.Length > 90)
			{
				slug = slug[..90].TrimEnd('-');
			}
			var baseCode = "up-" + slug;
			var code = baseCode;
			for (var n = 2; n < 10_000; n++)
			{
				var candidate = code;
				if (!await mRepository.GetQueryable<MapIcon>(i => i.Code == candidate).AnyAsync(cancellationToken))
				{
					return code;
				}
				code = $"{baseCode}-{n}";
			}
			throw new InvalidOperationException("No free icon code.");
		}

		private static string NormalizeTags(string? tags) =>
			string.Join(' ', (tags ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

		/// <summary>The file name without any folder and without control characters, cut to the column size; null when nothing is left.</summary>
		private static string? CleanFileName(string? fileName)
		{
			var name = Path.GetFileName((fileName ?? "").Replace('\\', '/'));
			var sb = new StringBuilder(name.Length);
			foreach (var c in name)
			{
				if (!char.IsControl(c))
				{
					sb.Append(c);
				}
			}
			var clean = sb.ToString().Trim();
			if (clean.Length > MapIconLimits.OriginalFileNameMaxLength)
			{
				clean = clean[..MapIconLimits.OriginalFileNameMaxLength];
			}
			return clean.Length == 0 ? null : clean;
		}

		private async Task<MapIconDto?> LoadDtoAsync(int iconId, CancellationToken cancellationToken)
		{
			var icon = await mRepository.GetQueryable<MapIcon>(i => i.Id == iconId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			return icon == null ? null : (await ToDtosAsync([icon], cancellationToken))[0];
		}

		private async Task<List<MapIconDto>> ToDtosAsync(List<MapIcon> icons, CancellationToken cancellationToken)
		{
			if (icons.Count == 0)
			{
				return [];
			}
			var ids = icons.Select(i => i.Id).ToList();
			var files = await mRepository.GetQueryable<MapIconFile>(f => ids.Contains(f.IconId)).AsNoTracking().ToListAsync(cancellationToken);
			var colors = await mRepository.GetQueryable<MapIconColor>().AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(cancellationToken);
			var byIcon = files.ToLookup(f => f.IconId);
			return icons.Select(icon => new MapIconDto(icon,
				colors.SelectMany(c => byIcon[icon.Id].Where(f => f.ColorId == c.Id).Select(f =>
					new MapIconFileDto(f, c.Key, mUrls.Absolute(f.FileKey) ?? "", mUrls.Absolute(f.PreviewKey))))
				.ToList())).ToList();
		}

		[GeneratedRegex("[^a-z0-9]+")]
		private static partial Regex SlugPattern();
	}
}
