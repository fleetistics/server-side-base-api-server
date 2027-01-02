using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum ExpenseFileOutcome
	{
		Done,
		ExpenseNotFound,
		FileNotFound,
		/// <summary>The file is listed but it is gone.</summary>
		FileMissing,
		/// <summary>Empty, too large, a video or not one of the allowed kinds.</summary>
		FileRejected,
		TooManyFiles,
		FileStorageUnavailable,
	}

	public sealed record ExpenseFileResult(ExpenseFileOutcome Outcome, ExpenseFileDto? File = null, Stream? Content = null);

	/// <summary>The receipts of an expense: pictures and PDFs. Adding one does not change the expense or its Version. None is removed.</summary>
	public interface IExpenseFilesService
	{
		/// <summary>The body is the file itself; it is read only when the expense can take one more.</summary>
		Task<ExpenseFileResult> AddAsync(int companyId, int userId, int expenseId, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<ExpenseFileResult> OpenAsync(int companyId, int userId, int expenseId, int fileId, CancellationToken cancellationToken);
	}

	public sealed class ExpenseFilesService : IExpenseFilesService
	{
		public ExpenseFilesService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<ExpenseFilesService> logger)
		{
			mAccess = access;
			mRepository = repository;
			mStore = store;
			mProcessor = processor;
			mTime = time;
			mLogger = logger;
		}

		public async Task<ExpenseFileResult> AddAsync(int companyId, int userId, int expenseId, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(ExpenseFileOutcome.FileStorageUnavailable);
			if (!await ExpenseExistsAsync(companyId, userId, expenseId, cancellationToken)) return new(ExpenseFileOutcome.ExpenseNotFound);
			// Asked here before anything is read, and again under the lock, which decides.
			if (await CountAsync(expenseId, cancellationToken) >= ExpenseLimits.Files) return new(ExpenseFileOutcome.TooManyFiles);
			if (length is <= 0 or > ExpenseLimits.FileBytes) return new(ExpenseFileOutcome.FileRejected);

			var head = new byte[IncidentFileTypes.HeadLength];
			var headLength = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
			var type = IncidentFileTypes.Detect(head.AsSpan(0, headLength));
			if (type == null || type.Kind == IncidentFileKind.Video) return new(ExpenseFileOutcome.FileRejected);
			const int limit = ExpenseLimits.FileBytes;

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + type.Extension;
			long? size;
			if (type.Kind == IncidentFileKind.Photo)
			{
				var picture = await ReadAllAsync(head.AsMemory(0, headLength), body, limit, cancellationToken);
				var processed = picture == null ? null : await mProcessor.ProcessAsync(picture, cancellationToken);
				if (processed == null) return new(ExpenseFileOutcome.FileRejected);
				// The limit is on what was sent; the stored JPEG may be a little larger.
				size = await mStore.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken);
			}
			else
			{
				size = await mStore.WriteAsync(fileName, head.AsMemory(0, headLength), body, limit, cancellationToken);
			}
			if (size == null) return new(ExpenseFileOutcome.FileRejected);

			var row = new FleetExpenseFile
			{
				ExpenseId = expenseId, KindId = type.Kind, FileName = fileName, OriginalName = DisplayName(name), ContentType = type.ContentType, SizeBytes = size.Value,
				UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			return await SaveAsync(companyId, row, cancellationToken);
		}

		private async Task<ExpenseFileResult> SaveAsync(int companyId, FleetExpenseFile row, CancellationToken cancellationToken)
		{
			var keepFile = false;
			var commitStarted = false;
			try
			{
				var outcome = ExpenseFileOutcome.Done;
				var db = mRepository.DbContext;
				Task Save() => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					// The expense row is locked until the end, so parallel uploads are counted one after the other. It is not written, so its Version stays.
					var locked = await db.Database.SqlQuery<int>($"""
						SELECT "Id" AS "Value" FROM fleet_expense WHERE "Id" = {row.ExpenseId} AND "CompanyId" = {companyId} FOR UPDATE
						""").ToListAsync(cancellationToken);
					// A run after a commit whose answer was lost must find its own row, not add a second one.
					if (commitStarted && await IdOfAsync(row.FileName, cancellationToken) is var earlier && earlier != 0)
					{
						row.Id = earlier;
						outcome = ExpenseFileOutcome.Done;
						return;
					}
					if (locked.Count == 0) outcome = ExpenseFileOutcome.ExpenseNotFound;
					else if (await CountAsync(row.ExpenseId, cancellationToken) >= ExpenseLimits.Files) outcome = ExpenseFileOutcome.TooManyFiles;
					else
					{
						outcome = ExpenseFileOutcome.Done;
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
						mLogger.LogError(check, "Unknown whether the receipt file {FileName} was saved; it is kept", row.FileName);
						throw;
					}
					if (id == 0) throw;
					mLogger.LogWarning(e, "The receipt file {FileName} was saved although saving reported an error", row.FileName);
					row.Id = id;
					outcome = ExpenseFileOutcome.Done;
				}
				db.ChangeTracker.Clear();
				keepFile = outcome == ExpenseFileOutcome.Done;
				return keepFile
					? new(outcome, new ExpenseFileDto { Id = row.Id, KindId = row.KindId, Name = row.OriginalName, ContentType = row.ContentType, SizeBytes = row.SizeBytes })
					: new(outcome);
			}
			finally
			{
				if (!keepFile) TryDelete(row.FileName);
			}
		}

		public async Task<ExpenseFileResult> OpenAsync(int companyId, int userId, int expenseId, int fileId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(ExpenseFileOutcome.FileStorageUnavailable);
			if (!await ExpenseExistsAsync(companyId, userId, expenseId, cancellationToken)) return new(ExpenseFileOutcome.ExpenseNotFound);
			var file = await mRepository.GetQueryable<FleetExpenseFile>(f => f.Id == fileId && f.ExpenseId == expenseId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (file == null) return new(ExpenseFileOutcome.FileNotFound);
			var stream = mStore.OpenRead(file.FileName);
			return stream == null
				? new(ExpenseFileOutcome.FileMissing)
				: new(ExpenseFileOutcome.Done, new ExpenseFileDto { Id = file.Id, KindId = file.KindId, Name = file.OriginalName, ContentType = file.ContentType, SizeBytes = file.SizeBytes }, stream);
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
			mRepository.GetQueryable<FleetExpenseFile>(f => f.FileName == fileName).AsNoTracking().Select(f => f.Id).SingleOrDefaultAsync(cancellationToken);

		private void TryDelete(string fileName)
		{
			try
			{
				mStore.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				mLogger.LogError(e, "Could not delete the receipt file {FileName}", fileName);
			}
		}

		private async Task<bool> ExpenseExistsAsync(int companyId, int userId, int expenseId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await ExpenseReach.Seen(mRepository, mAccess, reach, mRepository.GetQueryable<FleetExpense>(i => i.Id == expenseId && i.CompanyId == companyId)).AsNoTracking().AnyAsync(cancellationToken);
		}

		private Task<int> CountAsync(int expenseId, CancellationToken cancellationToken) =>
			mRepository.GetQueryable<FleetExpenseFile>(f => f.ExpenseId == expenseId).AsNoTracking().CountAsync(cancellationToken);

		/// <summary>The client's file name without folders and control characters, for display only.</summary>
		private static string DisplayName(string? name)
		{
			var clean = new string((name ?? "").Split('/', '\\')[^1].Where(c => !char.IsControl(c)).ToArray()).Trim();
			if (clean.Length > ExpenseLimits.Text) clean = clean[..(char.IsHighSurrogate(clean[ExpenseLimits.Text - 1]) ? ExpenseLimits.Text - 1 : ExpenseLimits.Text)];
			return clean.Length > 0 ? clean : "file";
		}

		private readonly IRepository mRepository;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly IIncidentFileStore mStore;
		private readonly IWorkOrderPhotoProcessor mProcessor;
		private readonly TimeProvider mTime;
		private readonly ILogger<ExpenseFilesService> mLogger;
	}
}
