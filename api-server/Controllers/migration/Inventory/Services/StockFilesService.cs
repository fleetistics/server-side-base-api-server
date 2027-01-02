using api_server.FleetManagement;
using db_model.FleetManagement;
using db_model.Inventory;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public sealed record StockFileContent(string Name, string ContentType, Stream Content);

	/// <summary>The picture and the specification of an item, kept in the private incident file folder. File names are never logged.</summary>
	public interface IStockFilesService
	{
		/// <summary>Adds or replaces the file of a kind. The body is the file itself.</summary>
		Task<StockResult<StockFileDto>> SaveAsync(int companyId, int userId, int itemId, short kindId, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<StockResult<StockFileContent>> OpenAsync(int companyId, int userId, int itemId, short kindId, CancellationToken cancellationToken);
		Task<StockResult<bool>> DeleteAsync(int companyId, int userId, int itemId, short kindId, CancellationToken cancellationToken);
	}

	public sealed class StockFilesService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, TimeProvider time, api_server.OrgAccess.IOrgAccessService access,
		ILogger<StockFilesService> logger) : IStockFilesService
	{
		public async Task<StockResult<StockFileDto>> SaveAsync(int companyId, int userId, int itemId, short kindId, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (kindId is not (StockItemFileKind.Picture or StockItemFileKind.Specification)) return StockOutcome.FileNotFound;
			if (!store.Available) return StockOutcome.FileStorageUnavailable;
			if (!await ItemExistsAsync(companyId, userId, itemId, cancellationToken)) return StockOutcome.StockItemNotFound;
			var maxSent = kindId == StockItemFileKind.Picture ? StockLimits.PictureBytes : StockLimits.PdfBytes;
			if (length <= 0 || length > maxSent) return StockOutcome.FileRejected;

			var head = new byte[IncidentFileTypes.HeadLength];
			var headLength = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
			var type = IncidentFileTypes.Detect(head.AsSpan(0, headLength));
			var picture = type?.Kind == IncidentFileKind.Photo;
			if (type == null || (!picture && (kindId == StockItemFileKind.Picture || type.Kind != IncidentFileKind.Pdf))) return StockOutcome.FileRejected;

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + type.Extension;
			long? size = null;
			if (picture)
			{
				var content = await ReadAllAsync(head.AsMemory(0, headLength), body, StockLimits.PictureBytes, cancellationToken);
				var processed = content == null ? null : await processor.ProcessAsync(content, cancellationToken);
				// The limit is on what was sent; the stored JPEG may be a little larger.
				if (processed != null) size = await store.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken);
			}
			else
			{
				size = await store.WriteAsync(fileName, head.AsMemory(0, headLength), body, StockLimits.PdfBytes, cancellationToken);
			}
			if (size == null) return StockOutcome.FileRejected;

			var row = new StockItemFile
			{
				CompanyId = companyId, ItemId = itemId, KindId = kindId, FileName = fileName, OriginalName = DisplayName(name), ContentType = type.ContentType,
				SizeBytes = size.Value, UploadedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime,
			};
			string? replaced = null;
			try
			{
				await StockTransactions.RunAsync(repository, async () =>
				{
					replaced = await RemoveRowAsync(companyId, itemId, kindId, cancellationToken);
					row.Id = 0;
					repository.Create(row);
					await repository.SaveAsync(cancellationToken);
					return (true, true);
				}, cancellationToken);
			}
			catch (Exception)
			{
				// Only a row that is certainly absent lets the new file go: an unreachable file is better than a row without one.
				repository.DbContext.ChangeTracker.Clear();
				if (!await repository.GetQueryable<StockItemFile>(f => f.FileName == fileName).AnyAsync(CancellationToken.None)) TryDelete(fileName, itemId);
				throw;
			}
			if (replaced != null) TryDelete(replaced, itemId);
			return new(StockOutcome.Done, new StockFileDto { KindId = kindId, Name = row.OriginalName, ContentType = row.ContentType, SizeBytes = row.SizeBytes, CreationDate = row.CreationDate });
		}

		/// <summary>In a transaction: locks the item, so that two changes of its files run one after the other, and removes the row of the kind. Gives its file name.</summary>
		private async Task<string?> RemoveRowAsync(int companyId, int itemId, short kindId, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM stock_item WHERE "Id" = {itemId} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			var old = await repository.GetQueryable<StockItemFile>(f => f.CompanyId == companyId && f.ItemId == itemId && f.KindId == kindId).SingleOrDefaultAsync(cancellationToken);
			if (old == null) return null;
			repository.DbContext.Remove(old);
			await repository.SaveAsync(cancellationToken);
			return old.FileName;
		}

		public async Task<StockResult<StockFileContent>> OpenAsync(int companyId, int userId, int itemId, short kindId, CancellationToken cancellationToken)
		{
			if (!store.Available) return StockOutcome.FileStorageUnavailable;
			if (!await ItemExistsAsync(companyId, userId, itemId, cancellationToken)) return StockOutcome.StockItemNotFound;
			var file = await repository.GetQueryable<StockItemFile>(f => f.CompanyId == companyId && f.ItemId == itemId && f.KindId == kindId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (file == null) return StockOutcome.FileNotFound;
			var stream = store.OpenRead(file.FileName);
			return stream == null ? new(StockOutcome.FileMissing) : new(StockOutcome.Done, new StockFileContent(file.OriginalName, file.ContentType, stream));
		}

		public async Task<StockResult<bool>> DeleteAsync(int companyId, int userId, int itemId, short kindId, CancellationToken cancellationToken)
		{
			if (!store.Available) return StockOutcome.FileStorageUnavailable;
			if (!await ItemExistsAsync(companyId, userId, itemId, cancellationToken)) return StockOutcome.StockItemNotFound;
			var removed = await StockTransactions.RunAsync(repository, async () => (await RemoveRowAsync(companyId, itemId, kindId, cancellationToken), true), cancellationToken);
			if (removed == null) return StockOutcome.FileNotFound;
			TryDelete(removed, itemId);
			return new(StockOutcome.Done, true);
		}

		private async Task<bool> ItemExistsAsync(int companyId, int userId, int itemId, CancellationToken cancellationToken) =>
			await access.OnUnits(await access.ReachAsync(companyId, userId, cancellationToken), repository.GetQueryable<StockItem>(i => i.CompanyId == companyId && i.Id == itemId), i => i.OrgUnitId)
				.AsNoTracking().AnyAsync(cancellationToken);

		private static async Task<byte[]?> ReadAllAsync(ReadOnlyMemory<byte> start, Stream rest, long limit, CancellationToken cancellationToken)
		{
			using var content = new MemoryStream();
			content.Write(start.Span);
			var block = new byte[81920];
			int read;
			while (content.Length <= limit && (read = await rest.ReadAsync(block, cancellationToken)) > 0) content.Write(block, 0, read);
			return content.Length > limit ? null : content.ToArray();
		}

		private void TryDelete(string fileName, int itemId)
		{
			try
			{
				store.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				// The exception text holds the path, so only its type is logged.
				logger.LogError("Could not delete a file of stock item {ItemId}: {Error}", itemId, e.GetType().Name);
			}
		}

		/// <summary>The client's file name without folders and control characters, for display only.</summary>
		private static string DisplayName(string? name)
		{
			const int max = StockLimits.FileName;
			var clean = new string((name ?? "").Split('/', '\\')[^1].Where(c => !char.IsControl(c)).ToArray()).Trim();
			if (clean.Length > max) clean = clean[..(char.IsHighSurrogate(clean[max - 1]) ? max - 1 : max)];
			return clean.Length > 0 ? clean : "file";
		}
	}
}
