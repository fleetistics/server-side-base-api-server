using System.Text.Json;
using api_server.BillingManagement;
using api_server.FleetManagement;
using api_server.FormBuilder;
using db_model.BillingManagement;
using db_model.CompanySettings;
using db_model.FormBuilder;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanySettings
{
	public enum CompanyLogoOutcome
	{
		Done,
		/// <summary>Empty, too large or not a PNG, JPG or WebP picture.</summary>
		FileRejected,
		FileStorageUnavailable,
		/// <summary>Someone else saved a logo at the same time.</summary>
		LogoChanged,
	}

	public interface ICompanyProfileService
	{
		Task<CompanyLogoDto> LogoAsync(int companyId, CancellationToken cancellationToken);
		Task<CompanyLogoOutcome> SaveLogoAsync(int companyId, int userId, Stream body, long? length, CancellationToken cancellationToken);
		Task RemoveLogoAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>
		/// The head of one document the caller can open, of one seller whose invoices the caller sees, or the caller's own when neither is given.
		/// Null when the caller may not see it.
		/// </summary>
		Task<LetterheadDto?> LetterheadAsync(int companyId, int? documentId, int? sellerCompanyId, CancellationToken cancellationToken);
	}

	public sealed class CompanyProfileService(IRepository repository, IIncidentFileStore store, IWorkOrderPhotoProcessor photos, IFormLogoProcessor logos,
		TimeProvider time, ILogger<CompanyProfileService> logger) : ICompanyProfileService
	{
		public async Task<CompanyLogoDto> LogoAsync(int companyId, CancellationToken cancellationToken) => new() { DataUrl = await DataUrlAsync(companyId, cancellationToken) };

		private async Task<string?> DataUrlAsync(int companyId, CancellationToken cancellationToken)
		{
			if (!store.Available) return null;
			var row = await repository.GetQueryable<CompanyDocumentLogo>(l => l.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return null;
			using var stream = store.OpenRead(row.FileName);
			if (stream == null) return null;
			using var content = new MemoryStream();
			await stream.CopyToAsync(content, cancellationToken);
			return $"data:{row.ContentType};base64,{Convert.ToBase64String(content.ToArray())}";
		}

		public async Task<CompanyLogoOutcome> SaveLogoAsync(int companyId, int userId, Stream body, long? length, CancellationToken cancellationToken)
		{
			if (!store.Available) return CompanyLogoOutcome.FileStorageUnavailable;
			if (length is <= 0 or > FormLimits.LogoBytes) return CompanyLogoOutcome.FileRejected;

			using var sent = new MemoryStream();
			var block = new byte[81920];
			int read;
			while (sent.Length <= FormLimits.LogoBytes && (read = await body.ReadAsync(block, cancellationToken)) > 0) sent.Write(block, 0, read);
			if (sent.Length == 0 || sent.Length > FormLimits.LogoBytes) return CompanyLogoOutcome.FileRejected;
			var content = sent.ToArray();

			// Processed as a form's logo: judged by the decoded content, without metadata, no SVG.
			var picture = await logos.ProcessAsync(content, cancellationToken);
			byte[] stored;
			int width, height;
			string contentType, extension;
			if (picture.Kind == FormLogoPictureKind.Transparent)
			{
				(stored, width, height, contentType, extension) = (picture.Png!, picture.Width, picture.Height, "image/png", ".png");
			}
			else
			{
				var photo = picture.Kind == FormLogoPictureKind.Opaque ? await photos.ProcessAsync(content, cancellationToken) : null;
				if (photo == null) return CompanyLogoOutcome.FileRejected;
				(stored, width, height, contentType, extension) = (photo.Jpeg, photo.Width, photo.Height, "image/jpeg", ".jpg");
			}

			// The file first, then the row: a row never points to a file that was not written.
			var fileName = Guid.NewGuid().ToString("N") + extension;
			var size = await store.WriteAsync(fileName, stored, Stream.Null, int.MaxValue, cancellationToken);
			if (size == null) return CompanyLogoOutcome.FileRejected;
			string? replaced = null;
			try
			{
				var row = await repository.GetQueryable<CompanyDocumentLogo>(l => l.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if (row == null)
				{
					row = new CompanyDocumentLogo { CompanyId = companyId, FileName = fileName, ContentType = contentType };
					repository.Create(row);
				}
				else replaced = row.FileName;
				row.FileName = fileName;
				row.ContentType = contentType;
				row.Width = width;
				row.Height = height;
				row.SizeBytes = size.Value;
				row.UploadedByUserId = userId;
				row.CreationDate = time.GetUtcNow().UtcDateTime;
				// Not cancelled with the request: a write that was sent may succeed although the call throws.
				await repository.SaveAsync(CancellationToken.None);
			}
			catch (DbUpdateException)
			{
				repository.DbContext.ChangeTracker.Clear();
				await DeleteUnusedAsync(fileName);
				return CompanyLogoOutcome.LogoChanged;
			}
			if (replaced != null) await DeleteUnusedAsync(replaced);
			return CompanyLogoOutcome.Done;
		}

		public async Task RemoveLogoAsync(int companyId, CancellationToken cancellationToken)
		{
			var row = await repository.GetQueryable<CompanyDocumentLogo>(l => l.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return;
			repository.Delete(row);
			await repository.SaveAsync(cancellationToken);
			await DeleteUnusedAsync(row.FileName);
		}

		/// <summary>Only a file no row names is removed; on doubt it is kept.</summary>
		private async Task DeleteUnusedAsync(string fileName)
		{
			try
			{
				if (!await repository.GetQueryable<CompanyDocumentLogo>(l => l.FileName == fileName).AsNoTracking().AnyAsync()) store.Delete(fileName);
			}
			catch (Exception e)
			{
				logger.LogError(e, "The logo file {FileName} could not be checked or removed; it is kept", fileName);
			}
		}

		public async Task<LetterheadDto?> LetterheadAsync(int companyId, int? documentId, int? sellerCompanyId, CancellationToken cancellationToken)
		{
			var seller = companyId;
			if (documentId is { } id)
			{
				var documents = repository.GetQueryable<BillingDocument>(d => d.Id == id).AsNoTracking();
				var own = await documents.AnyAsync(d => d.SellerCompanyId == companyId, cancellationToken);
				if (!own)
				{
					var bought = documents.Where(d => d.BuyerCompanyId == companyId);
					var found = await bought.Where(PurchaseRules.QuoteVisible).Select(d => (int?)d.SellerCompanyId).FirstOrDefaultAsync(cancellationToken)
						?? await bought.Where(PurchaseRules.OrderVisible).Select(d => (int?)d.SellerCompanyId).FirstOrDefaultAsync(cancellationToken)
						?? await bought.Where(PurchaseRules.InvoiceVisible).Select(d => (int?)d.SellerCompanyId).FirstOrDefaultAsync(cancellationToken);
					if (found == null) return null;
					seller = found.Value;
				}
			}
			else if (sellerCompanyId is { } other && other != companyId)
			{
				if (!await repository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == other && d.BuyerCompanyId == companyId).Where(PurchaseRules.InvoiceVisible).AnyAsync(cancellationToken))
					return null;
				seller = other;
			}

			var rows = await repository.GetQueryable<UserSettings>(s => s.UserId == null && s.CompanyId == seller && s.ClientApplicationId == null && s.ClientDevicePlatformId == null
					&& (s.Name == CompanySettingNames.SupportEmail || s.Name == CompanySettingNames.ServiceArea) && s.Value != null)
				.AsNoTracking().OrderBy(s => s.Id).ToListAsync(cancellationToken);
			string? Stored(string name) => rows.FirstOrDefault(r => r.Name == name)?.Value;
			return new LetterheadDto
			{
				SupportEmail = SupportEmailOf(Stored(CompanySettingNames.SupportEmail)),
				ServiceArea = ServiceAreaLine(Stored(CompanySettingNames.ServiceArea)),
				LogoDataUrl = await DataUrlAsync(seller, cancellationToken),
			};
		}

		/// <summary>The address of a stored support email value; null when not set or not readable.</summary>
		public static string? SupportEmailOf(string? stored)
		{
			if (stored == null || !CompanySettingValidator.Validate(CompanySettingNames.SupportEmail, stored).Ok) return null;
			return JsonSerializer.Deserialize<string>(stored);
		}

		private static string? ServiceAreaLine(string? stored)
		{
			if (stored == null || !CompanySettingValidator.Validate(CompanySettingNames.ServiceArea, stored).Ok) return null;
			using var json = JsonDocument.Parse(stored);
			return $"Service area: {json.RootElement.GetProperty("Radius").GetInt32()} miles around {json.RootElement.GetProperty("Base").GetString()}";
		}
	}
}
