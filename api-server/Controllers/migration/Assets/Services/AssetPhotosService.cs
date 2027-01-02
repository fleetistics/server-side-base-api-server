using api_server.FleetManagement;
using api_server.Inventory;
using api_server.OrgAccess;
using db_model.Assets;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Assets
{
	public enum AssetPhotoOutcome
	{
		Done,
		/// <summary>No such asset in the caller's company. 404 <c>AssetNotFound</c>.</summary>
		AssetNotFound,
		/// <summary>The asset has no photo, or its file is gone. 404 <c>PhotoNotFound</c>.</summary>
		PhotoNotFound,
		/// <summary>Not a JPEG, PNG or WebP picture, or too large. 400 <c>FileRejected</c>.</summary>
		FileRejected,
		/// <summary>503 <c>FileStorageUnavailable</c>.</summary>
		FileStorageUnavailable,
	}

	public sealed record AssetPhotoResult(AssetPhotoOutcome Outcome, Stream? Content = null);

	public static class AssetPhotos
	{
		/// <summary>What a client sees of the stored name: enough to know that the photo is another one.</summary>
		public static string? Key(string? fileName) => fileName == null ? null : Path.GetFileNameWithoutExtension(fileName);
	}

	/// <summary>
	/// The one photo of an asset, kept and checked as the photos of a rideshare inspection: the type is read from the content, the size limit is the same, and what is stored is the processed
	/// JPEG. Only the asset's company reads or changes it. The old file goes only after the change is saved.
	/// </summary>
	public interface IAssetPhotosService
	{
		Task<AssetPhotoResult> SetAsync(int companyId, int userId, int assetId, Stream body, long? length, CancellationToken cancellationToken);
		Task<AssetPhotoResult> OpenAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken);
		Task<AssetPhotoResult> RemoveAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken);
	}

	public sealed class AssetPhotosService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor processor, ILogger<AssetPhotosService> logger, IOrgAccessService access) : IAssetPhotosService
	{
		public async Task<AssetPhotoResult> SetAsync(int companyId, int userId, int assetId, Stream body, long? length, CancellationToken cancellationToken)
		{
			if (!store.Available) return new(AssetPhotoOutcome.FileStorageUnavailable);
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (!await access.Vehicles(reach, Asset(companyId, assetId)).AsNoTracking().AnyAsync(cancellationToken)) return new(AssetPhotoOutcome.AssetNotFound);
			if (length is <= 0 or > IncidentLimits.PictureOrPdfBytes) return new(AssetPhotoOutcome.FileRejected);
			var picture = await ReadAsync(body, IncidentLimits.PictureOrPdfBytes, cancellationToken);
			var processed = picture == null ? null : await processor.ProcessAsync(picture, cancellationToken);
			if (processed == null) return new(AssetPhotoOutcome.FileRejected);

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + ".jpg";
			if (await store.WriteAsync(fileName, processed.Jpeg, Stream.Null, int.MaxValue, cancellationToken) == null) return new(AssetPhotoOutcome.FileRejected);
			var (outcome, old) = await ReplaceAsync(companyId, assetId, fileName, cancellationToken);
			if (outcome != AssetPhotoOutcome.Done) TryDelete(fileName);
			else if (old != null && old != fileName) TryDelete(old);
			return new(outcome);
		}

		public async Task<AssetPhotoResult> OpenAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken)
		{
			if (!store.Available) return new(AssetPhotoOutcome.FileStorageUnavailable);
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var row = await access.Vehicles(reach, Asset(companyId, assetId)).AsNoTracking().Select(a => new { a.PhotoFileName }).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return new(AssetPhotoOutcome.AssetNotFound);
			var stream = row.PhotoFileName == null ? null : store.OpenRead(row.PhotoFileName);
			return stream == null ? new(AssetPhotoOutcome.PhotoNotFound) : new(AssetPhotoOutcome.Done, stream);
		}

		public async Task<AssetPhotoResult> RemoveAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken)
		{
			if (!store.Available) return new(AssetPhotoOutcome.FileStorageUnavailable);
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (!await access.SeesVehicleAsync(reach, assetId, cancellationToken)) return new(AssetPhotoOutcome.AssetNotFound);
			var (outcome, old) = await ReplaceAsync(companyId, assetId, null, cancellationToken);
			if (old != null) TryDelete(old);
			return new(outcome);
		}

		/// <summary>Sets the stored name under the asset's row lock and hands back the one it replaced. An error after a commit leaves both files.</summary>
		private async Task<(AssetPhotoOutcome Outcome, string? Old)> ReplaceAsync(int companyId, int assetId, string? fileName, CancellationToken cancellationToken)
		{
			string? old = null;
			var outcome = await StockTransactions.RunAsync(repository, async () =>
			{
				old = null;
				await repository.DbContext.Database.SqlQuery<int>($"""SELECT "Id" AS "Value" FROM asset_company_asset WHERE "Id" = {assetId} AND "CompanyId" = {companyId} FOR UPDATE""").ToListAsync(cancellationToken);
				var asset = await Asset(companyId, assetId).AsTracking().FirstOrDefaultAsync(cancellationToken);
				if (asset == null) return (AssetPhotoOutcome.AssetNotFound, false);
				old = asset.PhotoFileName;
				if (old == fileName) return (AssetPhotoOutcome.Done, false);
				asset.PhotoFileName = fileName;
				await repository.SaveAsync(cancellationToken);
				return (AssetPhotoOutcome.Done, true);
			}, cancellationToken);
			repository.DbContext.ChangeTracker.Clear();
			return (outcome, outcome == AssetPhotoOutcome.Done ? old : null);
		}

		private IQueryable<CompanyAsset> Asset(int companyId, int assetId) => repository.GetQueryable<CompanyAsset>(a => a.Id == assetId && a.CompanyId == companyId);

		/// <summary>A picture in memory, or null when it is larger than the limit.</summary>
		private static async Task<byte[]?> ReadAsync(Stream body, int limit, CancellationToken cancellationToken)
		{
			using var content = new MemoryStream();
			var block = new byte[81920];
			int read;
			while (content.Length <= limit && (read = await body.ReadAsync(block, cancellationToken)) > 0) content.Write(block, 0, read);
			return content.Length > limit ? null : content.ToArray();
		}

		private void TryDelete(string fileName)
		{
			try
			{
				store.Delete(fileName);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				logger.LogError(e, "Could not delete the asset photo {FileName}", fileName);
			}
		}
	}
}
