using api_server.FleetManagement;
using db_model.FleetManagement;
using db_model.Roadside;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Roadside
{
	public sealed record RoadsideFileResult(IncidentFileOutcome Outcome, RoadsideFileDto? File = null, Stream? Content = null);

	/// <summary>
	/// The photos, videos and PDFs of a roadside event, kept and checked as those of an incident (the same store, kinds and limits). Adding one does not
	/// change the event or its version. None is removed. <c>IncidentNotFound</c> means there is no such event.
	/// </summary>
	public interface IRoadsideFilesService
	{
		Task<RoadsideFileResult> AddAsync(int companyId, int userId, int eventId, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<RoadsideFileResult> OpenAsync(int companyId, int userId, int eventId, int fileId, CancellationToken cancellationToken);
	}

	public sealed class RoadsideFilesService : IRoadsideFilesService
	{
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		public RoadsideFilesService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<RoadsideFilesService> logger)
		{
			mRepository = repository;
			mStore = store;
			mProcessor = processor;
			mAccess = access;
			mTime = time;
			mLogger = logger;
		}

		public async Task<RoadsideFileResult> AddAsync(int companyId, int userId, int eventId, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(IncidentFileOutcome.FileStorageUnavailable);
			if (!await EventExistsAsync(companyId, userId, eventId, cancellationToken)) return new(IncidentFileOutcome.IncidentNotFound);
			// Asked here before anything is read, and again under the lock, which decides.
			if (await CountAsync(eventId, cancellationToken) >= IncidentLimits.Files) return new(IncidentFileOutcome.TooManyFiles);
			if (length is <= 0 or > IncidentLimits.VideoBytes) return new(IncidentFileOutcome.FileRejected);

			var head = new byte[IncidentFileTypes.HeadLength];
			var headLength = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
			var type = IncidentFileTypes.Detect(head.AsSpan(0, headLength));
			if (type == null) return new(IncidentFileOutcome.FileRejected);
			var limit = type.Kind == IncidentFileKind.Video ? IncidentLimits.VideoBytes : IncidentLimits.PictureOrPdfBytes;
			if (length > limit) return new(IncidentFileOutcome.FileRejected);

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + type.Extension;
			long? size;
			if (type.Kind == IncidentFileKind.Photo)
			{
				var picture = await ReadAllAsync(head.AsMemory(0, headLength), body, limit, cancellationToken);
				var processed = picture == null ? null : await mProcessor.ProcessAsync(picture, cancellationToken);
				if (processed == null) return new(IncidentFileOutcome.FileRejected);
				// The limit is on what was sent; the stored JPEG may be a little larger.
				size = await mStore.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken);
			}
			else
			{
				size = await mStore.WriteAsync(fileName, head.AsMemory(0, headLength), body, limit, cancellationToken);
			}
			if (size == null) return new(IncidentFileOutcome.FileRejected);

			var row = new RoadsideEventFile
			{
				EventId = eventId, KindId = type.Kind, FileName = fileName, OriginalName = DisplayName(name), ContentType = type.ContentType, SizeBytes = size.Value,
				UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			return await SaveAsync(companyId, row, cancellationToken);
		}

		private async Task<RoadsideFileResult> SaveAsync(int companyId, RoadsideEventFile row, CancellationToken cancellationToken)
		{
			var keepFile = false;
			var commitStarted = false;
			try
			{
				var outcome = IncidentFileOutcome.Done;
				var db = mRepository.DbContext;
				Task Save() => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The event row is locked until the end, so parallel uploads are counted one after the other. It is not written, so its Version stays.
					var locked = await db.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM roadside_event WHERE "Id" = {row.EventId} AND "CompanyId" = {companyId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					// A run after a commit whose answer was lost must find its own row, not add a second one.
					if (commitStarted && await IdOfAsync(row.FileName, cancellationToken) is var earlier && earlier != 0)
					{
						row.Id = earlier;
						outcome = IncidentFileOutcome.Done;
						return;
					}
					if (locked.Count == 0) outcome = IncidentFileOutcome.IncidentNotFound;
					else if (await CountAsync(row.EventId, cancellationToken) >= IncidentLimits.Files) outcome = IncidentFileOutcome.TooManyFiles;
					else
					{
						outcome = IncidentFileOutcome.Done;
						row.Id = 0;
						mRepository.Create(row);
						await mRepository.SaveAsync(cancellationToken);
						// Not cancelled with the request: a commit that was sent may succeed although the call throws.
						commitStarted = true;
						await transaction.CommitAsync(CancellationToken.None);
					}
				});
				try
				{
					await Save();
				}
				catch (Exception e) when (commitStarted)
				{
					// Only a row that is certainly absent lets the file go: an unreachable file is better than a row without one.
					int id;
					try
					{
						db.ChangeTracker.Clear();
						id = await IdOfAsync(row.FileName, CancellationToken.None);
					}
					catch (Exception check)
					{
						keepFile = true;
						mLogger.LogError(check, "Unknown whether the roadside file {FileName} was saved; it is kept", row.FileName);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "The roadside file {FileName} was saved although saving reported an error", row.FileName);
					row.Id = id;
					outcome = IncidentFileOutcome.Done;
				}
				db.ChangeTracker.Clear();
				keepFile = outcome == IncidentFileOutcome.Done;
				return keepFile
					? new(outcome, new RoadsideFileDto { Id = row.Id, KindId = row.KindId, Name = row.OriginalName, ContentType = row.ContentType, SizeBytes = row.SizeBytes })
					: new(outcome);
			}
			finally
			{
				if (!keepFile) TryDelete(row.FileName);
			}
		}

		public async Task<RoadsideFileResult> OpenAsync(int companyId, int userId, int eventId, int fileId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(IncidentFileOutcome.FileStorageUnavailable);
			if (!await EventExistsAsync(companyId, userId, eventId, cancellationToken)) return new(IncidentFileOutcome.IncidentNotFound);
			var file = await mRepository.GetQueryable<RoadsideEventFile>(f => f.Id == fileId && f.EventId == eventId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (file == null) return new(IncidentFileOutcome.FileNotFound);
			var stream = mStore.OpenRead(file.FileName);
			return stream == null
				? new(IncidentFileOutcome.FileMissing)
				: new(IncidentFileOutcome.Done, new RoadsideFileDto { Id = file.Id, KindId = file.KindId, Name = file.OriginalName, ContentType = file.ContentType, SizeBytes = file.SizeBytes }, stream);
		}

		/// <summary>A picture in memory, or null when it is larger than the limit.</summary>
		private static async Task<byte[]?> ReadAllAsync(ReadOnlyMemory<byte> start, Stream rest, int limit, CancellationToken cancellationToken)
		{
			using var content = new MemoryStream();
			content.Write(start.Span);
			var block = new byte[81920];
			int read;
			while (content.Length <= limit && (read = await rest.ReadAsync(block, cancellationToken)) > 0) content.Write(block, 0, read);
			return content.Length > limit ? null : content.ToArray();
		}

		private Task<int> IdOfAsync(string fileName, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<RoadsideEventFile>(f => f.FileName == fileName).AsNoTracking().Select(f => f.Id).SingleOrDefaultAsync(cancellationToken);

		private void TryDelete(string fileName)
		{
			try
			{
				mStore.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				mLogger.LogError(e, "Could not delete the roadside file {FileName}", fileName);
			}
		}

		/// <summary>False also for an event outside the caller's level (the caller's own as driver stay).</summary>
		private async Task<bool> EventExistsAsync(int companyId, int userId, int eventId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await mAccess.Records(reach, mRepository.GetQueryable<RoadsideEvent>(i => i.Id == eventId && i.CompanyId == companyId), e => (int?)e.CompanyAssetId, ownerId: e => e.DriverUserId)
				.AsNoTracking().AnyAsync(cancellationToken);
		}

		private Task<int> CountAsync(int eventId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<RoadsideEventFile>(f => f.EventId == eventId).AsNoTracking().CountAsync(cancellationToken);

		/// <summary>The client's file name without folders and control characters, for display only.</summary>
		private static string DisplayName(string? name)
		{
			var clean = new string((name ?? "").Split('/', '\\')[^1].Where(c => !char.IsControl(c)).ToArray()).Trim();
			if (clean.Length > IncidentLimits.Text) clean = clean[..(char.IsHighSurrogate(clean[IncidentLimits.Text - 1]) ? IncidentLimits.Text - 1 : IncidentLimits.Text)];
			return clean.Length > 0 ? clean : "file";
		}

		private readonly IRepository mRepository;
		private readonly IIncidentFileStore mStore;
		private readonly IWorkOrderPhotoProcessor mProcessor;
		private readonly TimeProvider mTime;
		private readonly ILogger<RoadsideFilesService> mLogger;
	}
}
