using api_server.FleetManagement;
using api_server.Inventory;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public sealed record ShipmentPhotoFile(SalesOutcome Outcome, Stream? Content = null);

	/// <summary>The photos of a shipment's packed box. Read by the seller and by the customer company of the order, no one else.</summary>
	public interface IShipmentPhotoService
	{
		/// <summary>The body is the picture itself; it is read only when the shipment can take one more.</summary>
		Task<SalesResult<SalesDetailDto>> AddAsync(int companyId, int userId, int orderId, int shipmentId, Stream body, long? length, string? name, CancellationToken cancellationToken);
		Task<ShipmentPhotoFile> OpenAsync(int companyId, bool asSeller, int orderId, int shipmentId, int photoId, CancellationToken cancellationToken);
	}

	public sealed class ShipmentPhotoService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, ISalesQuotesService quotes, TimeProvider time,
		ILogger<ShipmentPhotoService> logger) : IShipmentPhotoService
	{
		public const int FileBytes = 10 * 1024 * 1024;

		public async Task<SalesResult<SalesDetailDto>> AddAsync(int companyId, int userId, int orderId, int shipmentId, Stream body, long? length, string? name, CancellationToken cancellationToken)
		{
			if (!store.Available) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.FileStorageUnavailable);
			var quoteId = await QuoteOfAsync(companyId, true, orderId, cancellationToken);
			if (quoteId == null || !await repository.GetQueryable<BillingShipment>(s => s.Id == shipmentId && s.OrderId == orderId && s.CancelledAt == null).AnyAsync(cancellationToken))
				return SalesResult<SalesDetailDto>.Fail(SalesOutcome.ShipmentNotFound);
			// Asked here before anything is read, and again under the lock, which decides.
			if (await CountAsync(shipmentId, cancellationToken) >= OrderCareLimits.Photos) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.TooManyPhotos);
			if (length is <= 0 or > FileBytes) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.FileRejected);

			using var content = new MemoryStream();
			var block = new byte[81920];
			int read;
			while (content.Length <= FileBytes && (read = await body.ReadAsync(block, cancellationToken)) > 0) content.Write(block, 0, read);
			// The picture is judged by what it holds, and stored as a JPEG without metadata.
			var processed = content.Length is 0 or > FileBytes ? null : await processor.ProcessAsync(content.ToArray(), cancellationToken);
			if (processed == null) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.FileRejected);

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + ".jpg";
			var size = await store.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken);
			if (size == null) return SalesResult<SalesDetailDto>.Fail(SalesOutcome.FileRejected);
			try
			{
				var outcome = await StockTransactions.RunAsync<SalesOutcome>(repository, async () =>
				{
					await repository.DbContext.Database.ExecuteSqlAsync($"SELECT 1 FROM bill_document WHERE \"Id\" = {orderId} AND \"SellerCompanyId\" = {companyId} FOR UPDATE", cancellationToken);
					// A cancellation made during the upload is seen here: it holds the same order row.
					if (!await repository.GetQueryable<BillingShipment>(s => s.Id == shipmentId && s.OrderId == orderId && s.CancelledAt == null).AnyAsync(cancellationToken)) return (SalesOutcome.ShipmentNotFound, false);
					if (await CountAsync(shipmentId, cancellationToken) >= OrderCareLimits.Photos) return (SalesOutcome.TooManyPhotos, false);
					// The stored name is what finds the file; the name the sender used is not kept.
					repository.Create(new BillingShipmentPhoto { ShipmentId = shipmentId, FileName = fileName, ContentType = "image/jpeg", Size = size.Value, CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime });
					await repository.SaveAsync(cancellationToken);
					return (SalesOutcome.Done, true);
				}, cancellationToken);
				repository.DbContext.ChangeTracker.Clear();
				if (outcome != SalesOutcome.Done)
				{
					Remove(fileName);
					return SalesResult<SalesDetailDto>.Fail(outcome);
				}
			}
			catch
			{
				repository.DbContext.ChangeTracker.Clear();
				// Only a row that is certainly absent lets the file go.
				if (!await repository.GetQueryable<BillingShipmentPhoto>(p => p.FileName == fileName).AnyAsync(CancellationToken.None)) Remove(fileName);
				throw;
			}
			return await quotes.GetAsync(companyId, quoteId.Value, cancellationToken);
		}

		public async Task<ShipmentPhotoFile> OpenAsync(int companyId, bool asSeller, int orderId, int shipmentId, int photoId, CancellationToken cancellationToken)
		{
			if (!store.Available) return new(SalesOutcome.FileStorageUnavailable);
			if (await QuoteOfAsync(companyId, asSeller, orderId, cancellationToken) == null
				|| !await repository.GetQueryable<BillingShipment>(s => s.Id == shipmentId && s.OrderId == orderId && (asSeller || s.CancelledAt == null)).AnyAsync(cancellationToken))
				return new(SalesOutcome.ShipmentNotFound);
			var fileName = await repository.GetQueryable<BillingShipmentPhoto>(p => p.Id == photoId && p.ShipmentId == shipmentId).Select(p => p.FileName).FirstOrDefaultAsync(cancellationToken);
			var stream = fileName == null ? null : store.OpenRead(fileName);
			return stream == null ? new(SalesOutcome.ShipmentNotFound) : new(SalesOutcome.Done, stream);
		}

		/// <summary>The quote of a sales order that the company sold (or bought); null when it may not read it.</summary>
		private async Task<int?> QuoteOfAsync(int companyId, bool asSeller, int orderId, CancellationToken cancellationToken)
		{
			var quoteId = await repository.GetQueryable<BillingDocument>(d => d.Id == orderId && (asSeller ? d.SellerCompanyId == companyId : d.BuyerCompanyId == companyId))
				.Where(PurchaseRules.OrderVisible).Select(d => d.SourceQuoteId).FirstOrDefaultAsync(cancellationToken);
			return quoteId != null && await repository.GetQueryable<BillingSalesQuote>(q => q.DocumentId == quoteId).AnyAsync(cancellationToken) ? quoteId : null;
		}

		private Task<int> CountAsync(int shipmentId, CancellationToken cancellationToken) =>
			repository.GetQueryable<BillingShipmentPhoto>(p => p.ShipmentId == shipmentId).CountAsync(cancellationToken);

		private void Remove(string fileName)
		{
			try { store.Delete(fileName); }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) { logger.LogError(e, "Could not delete the shipment photo {FileName}", fileName); }
		}
	}
}
