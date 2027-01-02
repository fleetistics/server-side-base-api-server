using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.MediaViewer;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MediaViewer
{
	public interface IMediaViewerService
	{
		/// <summary>Null with the field and its message when a custom period is missing or reversed.</summary>
		Task<(MediaViewerPageDto? Page, string? Field, string? Message)> ListAsync(int companyId, int userId, MediaViewerQuery query, CancellationToken cancellationToken);
		Task<MediaViewerRowDto?> GetAsync(int companyId, int userId, string source, int id, CancellationToken cancellationToken);
		Task<List<MediaViewerPersonDto>> PeopleAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Null when none of the items exists in the company.</summary>
		Task<MediaViewerMarksResultDto?> MarkAsync(int companyId, int userId, MediaViewerMarksDto request, CancellationToken cancellationToken);
		/// <summary>The rows of the company among these items, in the order asked.</summary>
		Task<List<MediaViewerRowDto>> FindAsync(int companyId, int userId, IReadOnlyList<MediaViewerRefDto> items, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The photos of the maintenance orders and the photos and videos of the incidents of a company, read where they are. Every read goes through the
	/// order's or incident's company. Only the marks are written.
	/// </summary>
	public sealed class MediaViewerService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IMediaViewerService
	{
		// The order of files added at the same moment.
		private const int OrderKey = 1, IncidentKey = 2;

		/// <summary>What the two sources are united on; the rest of a row is read for the page only.</summary>
		private sealed class Key
		{
			public int Source { get; set; }
			public int Id { get; set; }
			public DateTime Created { get; set; }
		}

		private sealed class Photo
		{
			public FleetWorkOrderPhoto File { get; set; } = default!;
			public FleetWorkOrder Order { get; set; } = default!;
		}

		private sealed class IncidentMedia
		{
			public FleetIncidentFile File { get; set; } = default!;
			public FleetIncident Incident { get; set; } = default!;
		}

		private IQueryable<Photo> Photos(api_server.OrgAccess.OrgReach reach) =>
			from p in repository.GetQueryable<FleetWorkOrderPhoto>().AsNoTracking()
			join o in api_server.FleetManagement.WorkOrderReach.Seen(access, reach, repository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == reach.CompanyId)).AsNoTracking() on p.WorkOrderId equals o.Id
			select new Photo { File = p, Order = o };

		private IQueryable<IncidentMedia> IncidentFiles(api_server.OrgAccess.OrgReach reach) =>
			from f in repository.GetQueryable<FleetIncidentFile>(f => f.KindId == IncidentFileKind.Photo || f.KindId == IncidentFileKind.Video).AsNoTracking()
			join i in api_server.FleetManagement.IncidentReach.Seen(access, reach, repository.GetQueryable<FleetIncident>(i => i.CompanyId == reach.CompanyId)).AsNoTracking() on f.IncidentId equals i.Id
			select new IncidentMedia { File = f, Incident = i };

		private IQueryable<MediaViewerItem> Marks() => repository.GetQueryable<MediaViewerItem>().AsNoTracking();

		/// <summary>The files that pass the filters, of one source or both, as one query.</summary>
		private IQueryable<Key> Keys(api_server.OrgAccess.OrgReach reach, MediaViewerQuery query, DateTime? from, DateTime? to)
		{
			var flagged = query.Flags.Contains("flagged");
			var unflagged = query.Flags.Contains("unflagged");
			var locked = query.Flags.Contains("locked");
			var anyFlag = flagged || unflagged || locked;
			var archived = query.Archived;
			var people = query.People;
			var marks = Marks();
			var sources = new List<IQueryable<Key>>();

			if (query.Source != MediaViewerSource.Incident)
			{
				var rows = Photos(reach);
				if (from is { } start) rows = rows.Where(r => r.File.CreationDate >= start);
				if (to is { } end) rows = rows.Where(r => r.File.CreationDate < end);
				if (people.Length > 0) rows = rows.Where(r => people.Contains(r.File.UploadedByUserId));
				rows = rows.Where(r => marks.Any(m => m.WorkOrderPhotoId == r.File.Id && m.IsArchived) == archived);
				// Several flags mean any of them.
				if (anyFlag)
					rows = rows.Where(r => (flagged && marks.Any(m => m.WorkOrderPhotoId == r.File.Id && m.IsFlagged))
						|| (unflagged && !marks.Any(m => m.WorkOrderPhotoId == r.File.Id && m.IsFlagged))
						|| (locked && marks.Any(m => m.WorkOrderPhotoId == r.File.Id && m.IsLocked)));
				sources.Add(rows.Select(r => new Key { Source = OrderKey, Id = r.File.Id, Created = r.File.CreationDate }));
			}
			if (query.Source != MediaViewerSource.Order)
			{
				var rows = IncidentFiles(reach);
				if (from is { } start) rows = rows.Where(r => r.File.CreationDate >= start);
				if (to is { } end) rows = rows.Where(r => r.File.CreationDate < end);
				if (people.Length > 0) rows = rows.Where(r => people.Contains(r.File.UploadedByUserId));
				rows = rows.Where(r => marks.Any(m => m.IncidentFileId == r.File.Id && m.IsArchived) == archived);
				if (anyFlag)
					rows = rows.Where(r => (flagged && marks.Any(m => m.IncidentFileId == r.File.Id && m.IsFlagged))
						|| (unflagged && !marks.Any(m => m.IncidentFileId == r.File.Id && m.IsFlagged))
						|| (locked && marks.Any(m => m.IncidentFileId == r.File.Id && m.IsLocked)));
				sources.Add(rows.Select(r => new Key { Source = IncidentKey, Id = r.File.Id, Created = r.File.CreationDate }));
			}
			return sources.Count == 1 ? sources[0] : sources[0].Concat(sources[1]);
		}

		/// <summary>The period as instants, in the company's zone; both days of a custom range are included.</summary>
		private async Task<(DateTime? From, DateTime? To, string? Field, string? Message)> PeriodAsync(int companyId, MediaViewerQuery query, CancellationToken cancellationToken)
		{
			var zone = AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(companyId, cancellationToken));
			var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
			if (query.Period == "custom")
			{
				if (query.From is not { } first) return (null, null, "From", "Give the first day.");
				if (query.To is not { } last) return (null, null, "To", "Give the last day.");
				if (last < first) return (null, null, "To", "The last day is before the first.");
				if (last == DateOnly.MaxValue) return (null, null, "To", "Give an earlier day.");
				return (AuditLogRules.StartOfDayUtc(first, zone), AuditLogRules.StartOfDayUtc(last.AddDays(1), zone), null, null);
			}
			var from = query.Period switch
			{
				"today" => today,
				"yesterday" => today.AddDays(-1),
				"30days" => today.AddDays(-29),
				"month" => new DateOnly(today.Year, today.Month, 1),
				_ => today.AddDays(-6),
			};
			return (AuditLogRules.StartOfDayUtc(from, zone), null, null, null);
		}

		public async Task<(MediaViewerPageDto? Page, string? Field, string? Message)> ListAsync(int companyId, int userId, MediaViewerQuery query, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var (from, to, field, message) = await PeriodAsync(companyId, query, cancellationToken);
			if (field != null) return (null, field, message);
			var keys = Keys(reach, query, from, to);
			var matching = await keys.CountAsync(cancellationToken);
			var page = await keys.OrderByDescending(k => k.Created).ThenBy(k => k.Source).ThenBy(k => k.Id)
				.Skip((query.Page - 1) * MediaViewerLimits.PageSize).Take(MediaViewerLimits.PageSize).ToListAsync(cancellationToken);
			var all = await Photos(reach).CountAsync(cancellationToken) + await IncidentFiles(reach).CountAsync(cancellationToken);
			var items = await RowsAsync(reach, page.Select(k => new MediaViewerRefDto { Source = SourceName(k.Source), Id = k.Id }).ToList(), cancellationToken);
			return (new MediaViewerPageDto { Items = items, TotalMatching = matching, All = all, Page = query.Page, PageSize = MediaViewerLimits.PageSize }, null, null);
		}

		private static string SourceName(int key) => key == OrderKey ? MediaViewerSource.Order : MediaViewerSource.Incident;

		/// <summary>The details of the items, one query per source, in the order given. What is not the company's is left out.</summary>
		private async Task<List<MediaViewerRowDto>> RowsAsync(api_server.OrgAccess.OrgReach reach, IReadOnlyList<MediaViewerRefDto> items, CancellationToken cancellationToken)
		{
			var photoIds = items.Where(r => r.Source == MediaViewerSource.Order).Select(r => r.Id).ToList();
			var fileIds = items.Where(r => r.Source == MediaViewerSource.Incident).Select(r => r.Id).ToList();
			var photos = photoIds.Count == 0 ? [] : await Photos(reach).Where(r => photoIds.Contains(r.File.Id)).ToListAsync(cancellationToken);
			var files = fileIds.Count == 0 ? [] : await IncidentFiles(reach).Where(r => fileIds.Contains(r.File.Id)).ToListAsync(cancellationToken);
			var marks = photos.Count + files.Count == 0 ? []
				: await Marks().Where(m => (m.WorkOrderPhotoId != null && photoIds.Contains(m.WorkOrderPhotoId.Value)) || (m.IncidentFileId != null && fileIds.Contains(m.IncidentFileId.Value)))
					.ToListAsync(cancellationToken);
			var personIds = photos.Select(r => r.File.UploadedByUserId).Concat(files.Select(r => r.File.UploadedByUserId)).Distinct().ToList();
			var names = await NamesAsync(personIds, cancellationToken);
			var companyId = reach.CompanyId;
			var assetIds = photos.Select(r => r.Order.CompanyAssetId).Concat(files.Select(r => r.Incident.CompanyAssetId).OfType<int>()).Distinct().ToList();
			var assets = assetIds.Count == 0 ? [] : await repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && assetIds.Contains(a.Id)).AsNoTracking()
				.ToDictionaryAsync(a => a.Id, a => a.AssetCode, cancellationToken);

			var rows = new Dictionary<(string, int), MediaViewerRowDto>();
			foreach (var r in photos)
			{
				var mark = marks.FirstOrDefault(m => m.WorkOrderPhotoId == r.File.Id);
				rows[(MediaViewerSource.Order, r.File.Id)] = new MediaViewerRowDto
				{
					Source = MediaViewerSource.Order, Id = r.File.Id, ParentId = r.Order.Id, Kind = "photo", Title = $"WO-{r.Order.Number} · {r.Order.Title}", Name = r.File.OriginalName,
					PersonName = names.GetValueOrDefault(r.File.UploadedByUserId) ?? "", AssetCode = assets.GetValueOrDefault(r.Order.CompanyAssetId), CreationDate = r.File.CreationDate,
					SizeBytes = r.File.SizeBytes, IsFlagged = mark?.IsFlagged ?? false, IsLocked = mark?.IsLocked ?? false, IsArchived = mark?.IsArchived ?? false,
				};
			}
			foreach (var r in files)
			{
				var mark = marks.FirstOrDefault(m => m.IncidentFileId == r.File.Id);
				rows[(MediaViewerSource.Incident, r.File.Id)] = new MediaViewerRowDto
				{
					Source = MediaViewerSource.Incident, Id = r.File.Id, ParentId = r.Incident.Id, Kind = r.File.KindId == IncidentFileKind.Video ? "video" : "photo",
					Title = $"{r.Incident.Code} · {r.Incident.Summary}", Name = r.File.OriginalName, PersonName = names.GetValueOrDefault(r.File.UploadedByUserId) ?? "",
					AssetCode = r.Incident.CompanyAssetId is int asset ? assets.GetValueOrDefault(asset) : null, CreationDate = r.File.CreationDate, SizeBytes = r.File.SizeBytes,
					IsFlagged = mark?.IsFlagged ?? false, IsLocked = mark?.IsLocked ?? false, IsArchived = mark?.IsArchived ?? false,
				};
			}
			return items.Select(r => rows.GetValueOrDefault((r.Source, r.Id))).OfType<MediaViewerRowDto>().ToList();
		}

		private async Task<Dictionary<int, string>> NamesAsync(List<int> ids, CancellationToken cancellationToken) =>
			ids.Count == 0 ? [] : await repository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking()
				.ToDictionaryAsync(u => u.Id, u => u.DisplayName ?? (u.FirstName + " " + u.LastName), cancellationToken);

		public async Task<List<MediaViewerRowDto>> FindAsync(int companyId, int userId, IReadOnlyList<MediaViewerRefDto> items, CancellationToken cancellationToken) =>
			await RowsAsync(await access.ReachAsync(companyId, userId, cancellationToken), items, cancellationToken);

		public async Task<MediaViewerRowDto?> GetAsync(int companyId, int userId, string source, int id, CancellationToken cancellationToken) =>
			(await RowsAsync(await access.ReachAsync(companyId, userId, cancellationToken), [new MediaViewerRefDto { Source = source, Id = id }], cancellationToken)).FirstOrDefault();

		public async Task<List<MediaViewerPersonDto>> PeopleAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var ids = await Photos(reach).Select(r => r.File.UploadedByUserId).Union(IncidentFiles(reach).Select(r => r.File.UploadedByUserId)).ToListAsync(cancellationToken);
			return (await NamesAsync(ids, cancellationToken)).Select(p => new MediaViewerPersonDto { Id = p.Key, Name = p.Value })
				.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id).ToList();
		}

		public Task<MediaViewerMarksResultDto?> MarkAsync(int companyId, int userId, MediaViewerMarksDto request, CancellationToken cancellationToken)
		{
			var items = request.Items.DistinctBy(r => (r.Source, r.Id)).ToList();
			var askedPhotos = items.Where(r => r.Source == MediaViewerSource.Order).Select(r => r.Id).ToArray();
			var askedFiles = items.Where(r => r.Source == MediaViewerSource.Incident).Select(r => r.Id).ToArray();
			return StockTransactions.RunAsync<MediaViewerMarksResultDto?>(repository, async () =>
			{
				var db = repository.DbContext.Database;
				// The file rows are locked in one order, photos then incident files, each by id, so that two requests cannot both add the marks of a file.
				var photos = askedPhotos.Length == 0 ? [] : await db.SqlQuery<int>($"""
					SELECT p."Id" AS "Value" FROM fleet_work_order_photo p JOIN fleet_work_order o ON o."Id" = p."WorkOrderId"
					WHERE p."Id" = ANY({askedPhotos}) AND o."CompanyId" = {companyId} ORDER BY p."Id" FOR UPDATE OF p
					""").ToListAsync(cancellationToken);
				var files = askedFiles.Length == 0 ? [] : await db.SqlQuery<int>($"""
					SELECT f."Id" AS "Value" FROM fleet_incident_file f JOIN fleet_incident i ON i."Id" = f."IncidentId"
					WHERE f."Id" = ANY({askedFiles}) AND i."CompanyId" = {companyId} AND f."KindId" IN (1, 2) ORDER BY f."Id" FOR UPDATE OF f
					""").ToListAsync(cancellationToken);
				// Files outside the caller's level answer like files that do not exist.
				var reach = await access.ReachAsync(companyId, userId, cancellationToken);
				if (!reach.IsAll)
				{
					photos = await Photos(reach).Where(r => photos.Contains(r.File.Id)).Select(r => r.File.Id).ToListAsync(cancellationToken);
					files = await IncidentFiles(reach).Where(r => files.Contains(r.File.Id)).Select(r => r.File.Id).ToListAsync(cancellationToken);
				}
				if (photos.Count + files.Count == 0) return (null, false);

				var marks = await repository.GetQueryable<MediaViewerItem>(m => (m.WorkOrderPhotoId != null && photos.Contains(m.WorkOrderPhotoId.Value))
					|| (m.IncidentFileId != null && files.Contains(m.IncidentFileId.Value))).ToListAsync(cancellationToken);
				var result = new MediaViewerMarksResultDto();
				foreach (var item in items)
				{
					var order = item.Source == MediaViewerSource.Order;
					if (!(order ? photos : files).Contains(item.Id))
					{
						result.NotFound.Add(item);
						continue;
					}
					var mark = marks.FirstOrDefault(m => order ? m.WorkOrderPhotoId == item.Id : m.IncidentFileId == item.Id);
					if ((request.Archived == true && mark?.IsLocked == true) || (request.Locked == true && mark?.IsArchived == true))
					{
						result.Refused.Add(item);
						continue;
					}
					result.Changed.Add(item);
					var isFlagged = request.Flagged ?? mark?.IsFlagged ?? false;
					var isLocked = request.Locked ?? mark?.IsLocked ?? false;
					var isArchived = request.Archived ?? mark?.IsArchived ?? false;
					if (mark == null)
					{
						// Clearing a mark that was never set needs no row.
						if (!isFlagged && !isLocked && !isArchived) continue;
						mark = new MediaViewerItem { WorkOrderPhotoId = order ? item.Id : null, IncidentFileId = order ? null : item.Id };
						repository.Create(mark);
					}
					else if (mark.IsFlagged == isFlagged && mark.IsLocked == isLocked && mark.IsArchived == isArchived) continue;
					(mark.IsFlagged, mark.IsLocked, mark.IsArchived, mark.ChangedByUserId) = (isFlagged, isLocked, isArchived, userId);
				}
				await repository.SaveAsync(cancellationToken);
				return (result, true);
			}, cancellationToken);
		}
	}
}
