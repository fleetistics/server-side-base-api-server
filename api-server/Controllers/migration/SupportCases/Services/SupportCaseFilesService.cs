using api_server.FleetManagement;
using db_model.FleetManagement;
using db_model.SupportCases;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SupportCases
{
	public enum SupportCaseFileOutcome
	{
		Done,
		CaseNotFound,
		CaseClosed,
		FileNotFound,
		/// <summary>The file is listed but it is gone.</summary>
		FileMissing,
		/// <summary>Empty, too large or not a picture or PDF.</summary>
		FileRejected,
		TooManyFiles,
		FileStorageUnavailable,
	}

	public sealed record SupportCaseFileResult(SupportCaseFileOutcome Outcome, SupportCaseFileDto? File = null, Stream? Content = null);

	/// <summary>The files of a case: pictures and PDFs, kept in the private incident file folder. None is removed. File names are never logged.</summary>
	public interface ISupportCaseFilesService
	{
		/// <summary>The body is the file itself; it is read only when the case can take one more.</summary>
		Task<SupportCaseFileResult> AddAsync(int companyId, int userId, int number, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<SupportCaseFileResult> OpenAsync(int companyId, int number, int fileId, CancellationToken cancellationToken);
	}

	public sealed class SupportCaseFilesService : ISupportCaseFilesService
	{
		public SupportCaseFilesService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, TimeProvider time,
			ILogger<SupportCaseFilesService> logger)
		{
			mRepository = repository;
			mStore = store;
			mProcessor = processor;
			mTime = time;
			mLogger = logger;
		}

		internal static SupportCaseFileDto ToDto(SupportCaseFile file) => new()
		{
			Id = file.Id, KindId = file.KindId, Name = file.OriginalName, ContentType = file.ContentType, SizeBytes = file.SizeBytes, CreationDate = file.CreationDate,
		};

		public async Task<SupportCaseFileResult> AddAsync(int companyId, int userId, int number, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(SupportCaseFileOutcome.FileStorageUnavailable);
			var item = await FindAsync(companyId, number, cancellationToken);
			if (item == null) return new(SupportCaseFileOutcome.CaseNotFound);
			// Asked here before anything is read, and again under the lock, which decides.
			if (item.StatusId == SupportCaseStatus.Closed) return new(SupportCaseFileOutcome.CaseClosed);
			if (await CountAsync(item.Id, cancellationToken) >= SupportCaseLimits.Files) return new(SupportCaseFileOutcome.TooManyFiles);
			if (length is <= 0 or > SupportCaseLimits.FileBytes) return new(SupportCaseFileOutcome.FileRejected);

			var head = new byte[IncidentFileTypes.HeadLength];
			var headLength = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
			var type = IncidentFileTypes.Detect(head.AsSpan(0, headLength));
			if (type == null || type.Kind == IncidentFileKind.Video) return new(SupportCaseFileOutcome.FileRejected);

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + type.Extension;
			long? size;
			if (type.Kind == IncidentFileKind.Photo)
			{
				var picture = await ReadAllAsync(head.AsMemory(0, headLength), body, SupportCaseLimits.FileBytes, cancellationToken);
				var processed = picture == null ? null : await mProcessor.ProcessAsync(picture, cancellationToken);
				if (processed == null) return new(SupportCaseFileOutcome.FileRejected);
				// The limit is on what was sent; the stored JPEG may be a little larger.
				size = await mStore.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken);
			}
			else
			{
				size = await mStore.WriteAsync(fileName, head.AsMemory(0, headLength), body, SupportCaseLimits.FileBytes, cancellationToken);
			}
			if (size == null) return new(SupportCaseFileOutcome.FileRejected);

			var row = new SupportCaseFile
			{
				CaseId = item.Id, KindId = type.Kind, FileName = fileName, OriginalName = DisplayName(name), ContentType = type.ContentType, SizeBytes = size.Value,
				UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			return await SaveAsync(row, cancellationToken);
		}

		private async Task<SupportCaseFileResult> SaveAsync(SupportCaseFile row, CancellationToken cancellationToken)
		{
			var keepFile = false;
			var commitStarted = false;
			try
			{
				var outcome = SupportCaseFileOutcome.Done;
				var db = mRepository.DbContext;
				Task Save() => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The case row is locked until the end: uploads are counted one after the other, and a close is wholly before or after.
					await db.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM support_case WHERE "Id" = {row.CaseId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					// A run after a commit whose answer was lost must find its own row, not add a second one.
					if (commitStarted && await IdOfAsync(row.FileName, cancellationToken) is var earlier && earlier != 0)
					{
						row.Id = earlier;
						outcome = SupportCaseFileOutcome.Done;
						return;
					}
					var item = await mRepository.GetQueryable<SupportCase>(c => c.Id == row.CaseId).SingleAsync(cancellationToken);
					if (item.StatusId == SupportCaseStatus.Closed) outcome = SupportCaseFileOutcome.CaseClosed;
					else if (await CountAsync(row.CaseId, cancellationToken) >= SupportCaseLimits.Files) outcome = SupportCaseFileOutcome.TooManyFiles;
					else
					{
						outcome = SupportCaseFileOutcome.Done;
						row.Id = 0;
						mRepository.Create(row);
						item.LastActivityDate = row.CreationDate;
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
						mLogger.LogError(check, "Unknown whether a file of case {CaseId} was saved; it is kept", row.CaseId);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "A file of case {CaseId} was saved although saving reported an error", row.CaseId);
					row.Id = id;
					outcome = SupportCaseFileOutcome.Done;
				}
				db.ChangeTracker.Clear();
				keepFile = outcome == SupportCaseFileOutcome.Done;
				return keepFile ? new(outcome, ToDto(row)) : new(outcome);
			}
			finally
			{
				if (!keepFile) TryDelete(row);
			}
		}

		public async Task<SupportCaseFileResult> OpenAsync(int companyId, int number, int fileId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(SupportCaseFileOutcome.FileStorageUnavailable);
			var item = await FindAsync(companyId, number, cancellationToken);
			if (item == null) return new(SupportCaseFileOutcome.CaseNotFound);
			var file = await mRepository.GetQueryable<SupportCaseFile>(f => f.Id == fileId && f.CaseId == item.Id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (file == null) return new(SupportCaseFileOutcome.FileNotFound);
			var stream = mStore.OpenRead(file.FileName);
			return stream == null ? new(SupportCaseFileOutcome.FileMissing) : new(SupportCaseFileOutcome.Done, ToDto(file), stream);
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

		private Task<SupportCase?> FindAsync(int companyId, int number, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<SupportCase>(c => c.CompanyId == companyId && c.Number == number).AsNoTracking().SingleOrDefaultAsync(cancellationToken);

		private Task<int> IdOfAsync(string fileName, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<SupportCaseFile>(f => f.FileName == fileName).AsNoTracking().Select(f => f.Id).SingleOrDefaultAsync(cancellationToken);

		private Task<int> CountAsync(int caseId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<SupportCaseFile>(f => f.CaseId == caseId).AsNoTracking().CountAsync(cancellationToken);

		private void TryDelete(SupportCaseFile row)
		{
			try
			{
				mStore.Delete(row.FileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				// The exception text holds the path, so only its type is logged.
				mLogger.LogError("Could not delete an unsaved file of case {CaseId}: {Error}", row.CaseId, e.GetType().Name);
			}
		}

		/// <summary>The client's file name without folders and control characters, for display only.</summary>
		private static string DisplayName(string? name)
		{
			const int max = SupportCaseLimits.FileName;
			var clean = new string((name ?? "").Split('/', '\\')[^1].Where(c => !char.IsControl(c)).ToArray()).Trim();
			if (clean.Length > max) clean = clean[..(char.IsHighSurrogate(clean[max - 1]) ? max - 1 : max)];
			return clean.Length > 0 ? clean : "file";
		}

		private readonly IRepository mRepository;
		private readonly IIncidentFileStore mStore;
		private readonly IWorkOrderPhotoProcessor mProcessor;
		private readonly TimeProvider mTime;
		private readonly ILogger<SupportCaseFilesService> mLogger;
	}
}
