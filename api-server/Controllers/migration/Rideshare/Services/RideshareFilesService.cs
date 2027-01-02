using api_server.FleetManagement;
using api_server.Inventory;
using db_model.FleetManagement;
using db_model.Rideshare;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	/// <summary><see cref="StageClosed"/>: the inspection the photo belongs to is finished or not yet due.</summary>
	public sealed record RideshareFileResult(IncidentFileOutcome Outcome, RideshareFileDto? File = null, Stream? Content = null, bool StageClosed = false);

	/// <summary>
	/// The photos of the two inspections of a reservation, kept and checked as the files of an incident, pictures only. A stage's photos can be added
	/// and removed until it is finished: check out while the reservation is reserved, check in while it is checked out. <c>IncidentNotFound</c> means
	/// there is no such reservation.
	/// </summary>
	public interface IRideshareFilesService
	{
		Task<RideshareFileResult> AddAsync(int companyId, int userId, int reservationId, short stage, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<RideshareFileResult> OpenAsync(int companyId, int userId, int reservationId, int fileId, CancellationToken cancellationToken);
		Task<RideshareFileResult> RemoveAsync(int companyId, int userId, int reservationId, int fileId, CancellationToken cancellationToken);
	}

	public sealed class RideshareFilesService : IRideshareFilesService
	{
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		public RideshareFilesService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<RideshareFilesService> logger)
		{
			mRepository = repository;
			mStore = store;
			mProcessor = processor;
			mAccess = access;
			mTime = time;
			mLogger = logger;
		}

		public async Task<RideshareFileResult> AddAsync(int companyId, int userId, int reservationId, short stage, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(IncidentFileOutcome.FileStorageUnavailable);
			if (stage is not (RideshareStage.Out or RideshareStage.In)) return new(IncidentFileOutcome.FileRejected);
			var status = await StatusAsync(companyId, userId, reservationId, cancellationToken);
			if (status == null) return new(IncidentFileOutcome.IncidentNotFound);
			if (!Open(status.Value, stage)) return new(IncidentFileOutcome.Done, StageClosed: true);
			// Asked here before anything is read, and again under the lock, which decides.
			if (await CountAsync(reservationId, stage, cancellationToken) >= RideshareLimits.Photos) return new(IncidentFileOutcome.TooManyFiles);
			if (length is <= 0 or > IncidentLimits.PictureOrPdfBytes) return new(IncidentFileOutcome.FileRejected);

			var head = new byte[IncidentFileTypes.HeadLength];
			var headLength = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
			var type = IncidentFileTypes.Detect(head.AsSpan(0, headLength));
			if (type == null || type.Kind != IncidentFileKind.Photo) return new(IncidentFileOutcome.FileRejected);
			var limit = IncidentLimits.PictureOrPdfBytes;

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + type.Extension;
			var picture = await ReadAllAsync(head.AsMemory(0, headLength), body, limit, cancellationToken);
			var processed = picture == null ? null : await mProcessor.ProcessAsync(picture, cancellationToken);
			if (processed == null) return new(IncidentFileOutcome.FileRejected);
			// The limit is on what was sent; the stored JPEG may be a little larger.
			var size = await mStore.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken);
			if (size == null) return new(IncidentFileOutcome.FileRejected);

			var row = new RideshareFile
			{
				ReservationId = reservationId, StageId = stage, KindId = type.Kind, FileName = fileName, OriginalName = DisplayName(name), ContentType = type.ContentType, SizeBytes = size.Value,
				UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			return await SaveAsync(companyId, row, cancellationToken);
		}

		private async Task<RideshareFileResult> SaveAsync(int companyId, RideshareFile row, CancellationToken cancellationToken)
		{
			var keepFile = false;
			var commitStarted = false;
			try
			{
				var outcome = IncidentFileOutcome.Done;
				var closed = false;
				var db = mRepository.DbContext;
				Task Save() => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The reservation is locked until the end, so parallel uploads are counted one after the other and the stage cannot be finished meanwhile.
					// It is not written, so its Version stays.
					var locked = await LockAsync(companyId, row.UploadedByUserId, row.ReservationId, cancellationToken);
					// A run after a commit whose answer was lost must find its own row, not add a second one.
					if (commitStarted && await IdOfAsync(row.FileName, cancellationToken) is var earlier && earlier != 0)
					{
						row.Id = earlier;
						outcome = IncidentFileOutcome.Done;
						return;
					}
					closed = locked != null && !Open(locked.Value, row.StageId);
					if (locked == null) outcome = IncidentFileOutcome.IncidentNotFound;
					else if (closed) outcome = IncidentFileOutcome.Done;
					else if (await CountAsync(row.ReservationId, row.StageId, cancellationToken) >= RideshareLimits.Photos) outcome = IncidentFileOutcome.TooManyFiles;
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
						mLogger.LogError(check, "Unknown whether the rideshare photo {FileName} was saved; it is kept", row.FileName);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "The case file {FileName} was saved although saving reported an error", row.FileName);
					row.Id = id;
					outcome = IncidentFileOutcome.Done;
				}
				db.ChangeTracker.Clear();
				keepFile = outcome == IncidentFileOutcome.Done && !closed;
				return keepFile ? new(outcome, Dto(row)) : new(outcome, StageClosed: closed);
			}
			finally
			{
				if (!keepFile) TryDelete(row.FileName);
			}
		}

		public async Task<RideshareFileResult> OpenAsync(int companyId, int userId, int reservationId, int fileId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(IncidentFileOutcome.FileStorageUnavailable);
			if (await StatusAsync(companyId, userId, reservationId, cancellationToken) == null) return new(IncidentFileOutcome.IncidentNotFound);
			var file = await mRepository.GetQueryable<RideshareFile>(f => f.Id == fileId && f.ReservationId == reservationId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (file == null) return new(IncidentFileOutcome.FileNotFound);
			var stream = mStore.OpenRead(file.FileName);
			return stream == null ? new(IncidentFileOutcome.FileMissing) : new(IncidentFileOutcome.Done, Dto(file), stream);
		}

		public async Task<RideshareFileResult> RemoveAsync(int companyId, int userId, int reservationId, int fileId, CancellationToken cancellationToken)
		{
			string? removed = null;
			var result = await StockTransactions.RunAsync(mRepository, async () =>
			{
				removed = null;
				var status = await LockAsync(companyId, userId, reservationId, cancellationToken);
				if (status == null) return (new RideshareFileResult(IncidentFileOutcome.IncidentNotFound), false);
				var file = await mRepository.GetQueryable<RideshareFile>(f => f.Id == fileId && f.ReservationId == reservationId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if (file == null) return (new RideshareFileResult(IncidentFileOutcome.FileNotFound), false);
				if (!Open(status.Value, file.StageId)) return (new RideshareFileResult(IncidentFileOutcome.Done, StageClosed: true), false);
				mRepository.DbContext.Remove(file);
				await mRepository.SaveAsync(cancellationToken);
				removed = file.FileName;
				return (new RideshareFileResult(IncidentFileOutcome.Done), true);
			}, cancellationToken);
			// Only after the row is certainly gone.
			if (removed != null) TryDelete(removed);
			return result;
		}

		private static bool Open(short status, short stage) => status == (stage == RideshareStage.Out ? RideshareStatus.Reserved : RideshareStatus.CheckedOut);

		private static RideshareFileDto Dto(RideshareFile f) => new() { Id = f.Id, StageId = f.StageId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes };

		/// <summary>The reservation's status; null also for one outside the caller's level (the caller's own stay).</summary>
		private async Task<short?> StatusAsync(int companyId, int userId, int reservationId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await mAccess.Records(reach, mRepository.GetQueryable<RideshareReservation>(r => r.Id == reservationId && r.CompanyId == companyId), r => (int?)r.CompanyAssetId, ownerId: r => (int?)r.DriverUserId)
				.AsNoTracking().Select(r => (short?)r.StatusId).SingleOrDefaultAsync(cancellationToken);
		}

		/// <summary>The reservation's status, with the row locked until the transaction ends.</summary>
		private async Task<short?> LockAsync(int companyId, int userId, int reservationId, CancellationToken cancellationToken)
		{
			await mRepository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM rideshare_reservation WHERE "Id" = {reservationId} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await StatusAsync(companyId, userId, reservationId, cancellationToken);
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
			mRepository.GetQueryable<RideshareFile>(f => f.FileName == fileName).AsNoTracking().Select(f => f.Id).SingleOrDefaultAsync(cancellationToken);

		private void TryDelete(string fileName)
		{
			try
			{
				mStore.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				mLogger.LogError(e, "Could not delete the rideshare photo {FileName}", fileName);
			}
		}

		private Task<int> CountAsync(int reservationId, short stage, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<RideshareFile>(f => f.ReservationId == reservationId && f.StageId == stage).AsNoTracking().CountAsync(cancellationToken);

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
		private readonly ILogger<RideshareFilesService> mLogger;
	}
}
