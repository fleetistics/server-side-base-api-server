using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum IncidentFileOutcome
	{
		Done,
		IncidentNotFound,
		FileNotFound,
		/// <summary>The file is listed but it is gone.</summary>
		FileMissing,
		/// <summary>Empty, too large or not one of the allowed kinds.</summary>
		FileRejected,
		TooManyFiles,
		FileStorageUnavailable,
	}

	public sealed record IncidentFileResult(IncidentFileOutcome Outcome, IncidentFileDto? File = null, Stream? Content = null);

	/// <summary>The photos, videos and PDFs of an incident. Adding one does not change the incident or its Version. None is removed.</summary>
	public interface IIncidentFilesService
	{
		/// <summary>The body is the file itself; it is read only when the incident can take one more.</summary>
		Task<IncidentFileResult> AddAsync(int companyId, int userId, int incidentId, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<IncidentFileResult> OpenAsync(int companyId, int userId, int incidentId, int fileId, CancellationToken cancellationToken);
	}

	public sealed class IncidentFilesService : IIncidentFilesService
	{
		public IncidentFilesService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, TimeProvider time, ILogger<IncidentFilesService> logger, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mStore = store;
			mProcessor = processor;
			mTime = time;
			mLogger = logger;
		}

		public async Task<IncidentFileResult> AddAsync(int companyId, int userId, int incidentId, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(IncidentFileOutcome.FileStorageUnavailable);
			if (!await IncidentExistsAsync(companyId, userId, incidentId, cancellationToken)) return new(IncidentFileOutcome.IncidentNotFound);
			// Asked here before anything is read, and again under the lock, which decides.
			if (await CountAsync(incidentId, cancellationToken) >= IncidentLimits.Files) return new(IncidentFileOutcome.TooManyFiles);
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

			var row = new FleetIncidentFile
			{
				IncidentId = incidentId, KindId = type.Kind, FileName = fileName, OriginalName = DisplayName(name), ContentType = type.ContentType, SizeBytes = size.Value,
				UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			return await SaveAsync(companyId, row, cancellationToken);
		}

		private async Task<IncidentFileResult> SaveAsync(int companyId, FleetIncidentFile row, CancellationToken cancellationToken)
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
					// The incident row is locked until the end, so parallel uploads are counted one after the other. It is not written, so its Version stays.
					var locked = await db.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM fleet_incident WHERE "Id" = {row.IncidentId} AND "CompanyId" = {companyId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					// A run after a commit whose answer was lost must find its own row, not add a second one.
					if (commitStarted && await IdOfAsync(row.FileName, cancellationToken) is var earlier && earlier != 0)
					{
						row.Id = earlier;
						outcome = IncidentFileOutcome.Done;
						return;
					}
					if (locked.Count == 0) outcome = IncidentFileOutcome.IncidentNotFound;
					else if (await CountAsync(row.IncidentId, cancellationToken) >= IncidentLimits.Files) outcome = IncidentFileOutcome.TooManyFiles;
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
						mLogger.LogError(check, "Unknown whether the incident file {FileName} was saved; it is kept", row.FileName);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "The incident file {FileName} was saved although saving reported an error", row.FileName);
					row.Id = id;
					outcome = IncidentFileOutcome.Done;
				}
				db.ChangeTracker.Clear();
				keepFile = outcome == IncidentFileOutcome.Done;
				return keepFile
					? new(outcome, new IncidentFileDto { Id = row.Id, KindId = row.KindId, Name = row.OriginalName, ContentType = row.ContentType, SizeBytes = row.SizeBytes })
					: new(outcome);
			}
			finally
			{
				if (!keepFile) TryDelete(row.FileName);
			}
		}

		public async Task<IncidentFileResult> OpenAsync(int companyId, int userId, int incidentId, int fileId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(IncidentFileOutcome.FileStorageUnavailable);
			if (!await IncidentExistsAsync(companyId, userId, incidentId, cancellationToken)) return new(IncidentFileOutcome.IncidentNotFound);
			var file = await mRepository.GetQueryable<FleetIncidentFile>(f => f.Id == fileId && f.IncidentId == incidentId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (file == null) return new(IncidentFileOutcome.FileNotFound);
			var stream = mStore.OpenRead(file.FileName);
			return stream == null
				? new(IncidentFileOutcome.FileMissing)
				: new(IncidentFileOutcome.Done, new IncidentFileDto { Id = file.Id, KindId = file.KindId, Name = file.OriginalName, ContentType = file.ContentType, SizeBytes = file.SizeBytes }, stream);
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
			mRepository.GetQueryable<FleetIncidentFile>(f => f.FileName == fileName).AsNoTracking().Select(f => f.Id).SingleOrDefaultAsync(cancellationToken);

		private void TryDelete(string fileName)
		{
			try
			{
				mStore.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				mLogger.LogError(e, "Could not delete the incident file {FileName}", fileName);
			}
		}

		private async Task<bool> IncidentExistsAsync(int companyId, int userId, int incidentId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await IncidentReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetIncident>(i => i.Id == incidentId && i.CompanyId == companyId)).AsNoTracking().AnyAsync(cancellationToken);
		}
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		private Task<int> CountAsync(int incidentId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<FleetIncidentFile>(f => f.IncidentId == incidentId).AsNoTracking().CountAsync(cancellationToken);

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
		private readonly ILogger<IncidentFilesService> mLogger;
	}
}
