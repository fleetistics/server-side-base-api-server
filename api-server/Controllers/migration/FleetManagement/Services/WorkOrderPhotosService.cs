using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum WorkOrderPhotoOutcome
	{
		Done,
		/// <summary>There is no such order in the caller's company.</summary>
		WorkOrderNotFound,
		PhotoNotFound,
		/// <summary>The photo is listed but its file is gone.</summary>
		PhotoFileMissing,
		/// <summary>Empty, too large, not JPG, PNG or WebP, or too many pixels.</summary>
		PhotoRejected,
		TooManyPhotos,
		PhotoStorageUnavailable,
	}

	public sealed record WorkOrderPhotoResult(WorkOrderPhotoOutcome Outcome, WorkOrderPhotoDto? Photo = null, Stream? Content = null);

	/// <summary>The photos of an order. Adding or removing one does not change the order or its Version.</summary>
	public interface IWorkOrderPhotosService
	{
		Task<WorkOrderPhotoResult> AddAsync(int companyId, int userId, int orderId, IFormFile file, CancellationToken cancellationToken);
		Task<WorkOrderPhotoResult> OpenAsync(int companyId, int userId, int orderId, int photoId, CancellationToken cancellationToken);
		Task<WorkOrderPhotoResult> RemoveAsync(int companyId, int userId, int orderId, int photoId, CancellationToken cancellationToken);
	}

	public sealed class WorkOrderPhotosService : IWorkOrderPhotosService
	{
		public WorkOrderPhotosService(IRepository repository, IWorkOrderPhotoStore store, IWorkOrderPhotoProcessor processor, TimeProvider time, ILogger<WorkOrderPhotosService> logger, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mStore = store;
			mProcessor = processor;
			mTime = time;
			mLogger = logger;
		}

		public async Task<WorkOrderPhotoResult> AddAsync(int companyId, int userId, int orderId, IFormFile file, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(WorkOrderPhotoOutcome.PhotoStorageUnavailable);
			if (!await OrderExistsAsync(companyId, userId, orderId, cancellationToken)) return new(WorkOrderPhotoOutcome.WorkOrderNotFound);
			// Asked here to save the work, and again under the lock, which decides.
			if (await CountAsync(orderId, cancellationToken) >= WorkOrderLimits.Photos) return new(WorkOrderPhotoOutcome.TooManyPhotos);
			if (file.Length <= 0 || file.Length > WorkOrderLimits.PhotoBytes) return new(WorkOrderPhotoOutcome.PhotoRejected);

			var content = new byte[file.Length];
			await using (var stream = file.OpenReadStream())
			{
				await stream.ReadExactlyAsync(content, cancellationToken);
			}
			var processed = await mProcessor.ProcessAsync(content, cancellationToken);
			if (processed == null) return new(WorkOrderPhotoOutcome.PhotoRejected);

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + ".jpg";
			await mStore.WriteAsync(fileName, processed.Jpeg, cancellationToken);
			var keepFile = false;
			var commitStarted = false;
			try
			{
				var row = new FleetWorkOrderPhoto
				{
					WorkOrderId = orderId, FileName = fileName, OriginalName = DisplayName(file.FileName), Width = processed.Width, Height = processed.Height,
					SizeBytes = processed.Jpeg.Length, UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
				};
				var outcome = WorkOrderPhotoOutcome.Done;
				var db = mRepository.DbContext;
				Task Save() => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The order row is locked until the end, so parallel uploads are counted one after the other. It is not written, so its Version stays.
					var locked = await db.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM fleet_work_order WHERE "Id" = {orderId} AND "CompanyId" = {companyId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					// A run after a commit whose answer was lost must find its own row, not add a second one.
					if (commitStarted && await IdOfAsync(fileName, cancellationToken) is var earlier && earlier != 0)
					{
						row.Id = earlier;
						outcome = WorkOrderPhotoOutcome.Done;
						return;
					}
					if (locked.Count == 0) outcome = WorkOrderPhotoOutcome.WorkOrderNotFound;
					else if (await CountAsync(orderId, cancellationToken) >= WorkOrderLimits.Photos) outcome = WorkOrderPhotoOutcome.TooManyPhotos;
					else
					{
						outcome = WorkOrderPhotoOutcome.Done;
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
					// The commit may or may not have happened. Only a row that is certainly absent lets the file go: an unreachable file is better than a photo without one.
					int id;
					try
					{
						db.ChangeTracker.Clear();
						id = await IdOfAsync(fileName, CancellationToken.None);
					}
					catch (Exception check)
					{
						keepFile = true;
						mLogger.LogError(check, "Unknown whether the work order photo {FileName} was saved; its file is kept", fileName);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "The work order photo {FileName} was saved although saving reported an error", fileName);
					row.Id = id;
					outcome = WorkOrderPhotoOutcome.Done;
				}
				db.ChangeTracker.Clear();
				keepFile = outcome == WorkOrderPhotoOutcome.Done;
				return keepFile ? new(outcome, new WorkOrderPhotoDto { Id = row.Id, Name = row.OriginalName, SizeBytes = row.SizeBytes }) : new(outcome);
			}
			finally
			{
				if (!keepFile) TryDelete(fileName);
			}
		}

		public async Task<WorkOrderPhotoResult> OpenAsync(int companyId, int userId, int orderId, int photoId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(WorkOrderPhotoOutcome.PhotoStorageUnavailable);
			if (!await OrderExistsAsync(companyId, userId, orderId, cancellationToken)) return new(WorkOrderPhotoOutcome.WorkOrderNotFound);
			var fileName = await mRepository.GetQueryable<FleetWorkOrderPhoto>(p => p.Id == photoId && p.WorkOrderId == orderId).AsNoTracking()
				.Select(p => p.FileName).SingleOrDefaultAsync(cancellationToken);
			if (fileName == null) return new(WorkOrderPhotoOutcome.PhotoNotFound);
			var stream = mStore.OpenRead(fileName);
			return stream == null ? new(WorkOrderPhotoOutcome.PhotoFileMissing) : new(WorkOrderPhotoOutcome.Done, Content: stream);
		}

		public async Task<WorkOrderPhotoResult> RemoveAsync(int companyId, int userId, int orderId, int photoId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(WorkOrderPhotoOutcome.PhotoStorageUnavailable);
			if (!await OrderExistsAsync(companyId, userId, orderId, cancellationToken)) return new(WorkOrderPhotoOutcome.WorkOrderNotFound);
			var row = await mRepository.GetQueryable<FleetWorkOrderPhoto>(p => p.Id == photoId && p.WorkOrderId == orderId).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return new(WorkOrderPhotoOutcome.PhotoNotFound);
			// The row first: what is left if the file cannot go is a file nobody can reach.
			mRepository.Delete(row);
			await mRepository.SaveAsync(cancellationToken);
			TryDelete(row.FileName);
			return new(WorkOrderPhotoOutcome.Done);
		}

		/// <summary>The id of the photo stored under this name, 0 when there is none.</summary>
		private Task<int> IdOfAsync(string fileName, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<FleetWorkOrderPhoto>(p => p.FileName == fileName).AsNoTracking().Select(p => p.Id).SingleOrDefaultAsync(cancellationToken);

		private void TryDelete(string fileName)
		{
			try
			{
				mStore.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				mLogger.LogError(e, "Could not delete the work order photo file {FileName}", fileName);
			}
		}

		private async Task<bool> OrderExistsAsync(int companyId, int userId, int orderId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await WorkOrderReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetWorkOrder>(o => o.Id == orderId && o.CompanyId == companyId)).AsNoTracking().AnyAsync(cancellationToken);
		}
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;

		private Task<int> CountAsync(int orderId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<FleetWorkOrderPhoto>(p => p.WorkOrderId == orderId).AsNoTracking().CountAsync(cancellationToken);

		/// <summary>The client's file name without folders and control characters, for display only.</summary>
		private static string DisplayName(string? name)
		{
			var clean = new string((name ?? "").Split('/', '\\')[^1].Where(c => !char.IsControl(c)).ToArray()).Trim();
			if (clean.Length > WorkOrderLimits.PhotoName) clean = clean[..(char.IsHighSurrogate(clean[WorkOrderLimits.PhotoName - 1]) ? WorkOrderLimits.PhotoName - 1 : WorkOrderLimits.PhotoName)];
			return clean.Length > 0 ? clean : "photo";
		}

		private readonly IRepository mRepository;
		private readonly IWorkOrderPhotoStore mStore;
		private readonly IWorkOrderPhotoProcessor mProcessor;
		private readonly TimeProvider mTime;
		private readonly ILogger<WorkOrderPhotosService> mLogger;
	}
}
