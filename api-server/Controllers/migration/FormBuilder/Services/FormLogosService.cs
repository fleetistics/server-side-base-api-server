using api_server.FleetManagement;
using db_model.FormBuilder;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FormBuilder
{
	public enum FormLogoOutcome
	{
		Done,
		LogoNotFound,
		/// <summary>The logo is listed but its file is gone.</summary>
		FileMissing,
		/// <summary>Empty, too large or not a PNG, JPG or WebP picture.</summary>
		FileRejected,
		FileStorageUnavailable,
	}

	public sealed record FormLogoResult(FormLogoOutcome Outcome, FormLogoDto? Logo = null, Stream? Content = null);

	/// <summary>The logos of forms, kept in the private file folder. A stored logo is never changed or removed.</summary>
	public interface IFormLogosService
	{
		Task<FormLogoResult> AddAsync(int companyId, int userId, Stream body, long? length, CancellationToken cancellationToken);
		Task<FormLogoResult> OpenAsync(int companyId, int logoId, CancellationToken cancellationToken);
	}

	public sealed class FormLogosService : IFormLogosService
	{
		public FormLogosService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor photos, IFormLogoProcessor logos, TimeProvider time,
			ILogger<FormLogosService> logger)
		{
			mRepository = repository;
			mStore = store;
			mPhotos = photos;
			mLogos = logos;
			mTime = time;
			mLogger = logger;
		}

		public async Task<FormLogoResult> AddAsync(int companyId, int userId, Stream body, long? length, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(FormLogoOutcome.FileStorageUnavailable);
			if (length is <= 0 or > FormLimits.LogoBytes) return new(FormLogoOutcome.FileRejected);

			using var sent = new MemoryStream();
			var block = new byte[81920];
			int read;
			while (sent.Length <= FormLimits.LogoBytes && (read = await body.ReadAsync(block, cancellationToken)) > 0) sent.Write(block, 0, read);
			if (sent.Length == 0 || sent.Length > FormLimits.LogoBytes) return new(FormLogoOutcome.FileRejected);
			var content = sent.ToArray();

			var picture = await mLogos.ProcessAsync(content, cancellationToken);
			byte[] stored;
			int width, height;
			string contentType, extension;
			if (picture.Kind == FormLogoPictureKind.Transparent)
			{
				(stored, width, height, contentType, extension) = (picture.Png!, picture.Width, picture.Height, "image/png", ".png");
			}
			else
			{
				var photo = picture.Kind == FormLogoPictureKind.Opaque ? await mPhotos.ProcessAsync(content, cancellationToken) : null;
				if (photo == null) return new(FormLogoOutcome.FileRejected);
				(stored, width, height, contentType, extension) = (photo.Jpeg, photo.Width, photo.Height, "image/jpeg", ".jpg");
			}

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + extension;
			// The limit is on what was sent; the stored picture may be a little larger.
			var size = await mStore.WriteAsync(fileName, stored, Stream.Null, int.MaxValue, cancellationToken);
			if (size == null) return new(FormLogoOutcome.FileRejected);
			var row = new CompanyFormLogo
			{
				CompanyId = companyId, FileName = fileName, ContentType = contentType, Width = width, Height = height, SizeBytes = size.Value,
				UploadedByUserId = userId, CreationDate = mTime.GetUtcNow().UtcDateTime,
			};
			try
			{
				mRepository.Create(row);
				// Not cancelled with the request: a write that was sent may succeed although the call throws.
				await mRepository.SaveAsync(CancellationToken.None);
			}
			catch (Exception)
			{
				await DeleteUnusedAsync(fileName);
				throw;
			}
			return new(FormLogoOutcome.Done, Dto(row));
		}

		public async Task<FormLogoResult> OpenAsync(int companyId, int logoId, CancellationToken cancellationToken)
		{
			if (!mStore.Available) return new(FormLogoOutcome.FileStorageUnavailable);
			var row = await mRepository.GetQueryable<CompanyFormLogo>(l => l.Id == logoId && l.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return new(FormLogoOutcome.LogoNotFound);
			var stream = mStore.OpenRead(row.FileName);
			return stream == null ? new(FormLogoOutcome.FileMissing) : new(FormLogoOutcome.Done, Dto(row), stream);
		}

		/// <summary>Only a row that is certainly absent lets the file go: an unreachable file is better than a row without one.</summary>
		private async Task DeleteUnusedAsync(string fileName)
		{
			try
			{
				mRepository.DbContext.ChangeTracker.Clear();
				if (!await mRepository.GetQueryable<CompanyFormLogo>(l => l.FileName == fileName).AsNoTracking().AnyAsync()) mStore.Delete(fileName);
			}
			catch (Exception e)
			{
				mLogger.LogError(e, "The logo file {FileName} could not be checked or removed; it is kept", fileName);
			}
		}

		private static FormLogoDto Dto(CompanyFormLogo row) =>
			new() { Id = row.Id, ContentType = row.ContentType, Width = row.Width, Height = row.Height, SizeBytes = row.SizeBytes };

		private readonly IRepository mRepository;
		private readonly IIncidentFileStore mStore;
		private readonly IWorkOrderPhotoProcessor mPhotos;
		private readonly IFormLogoProcessor mLogos;
		private readonly TimeProvider mTime;
		private readonly ILogger<FormLogosService> mLogger;
	}
}
