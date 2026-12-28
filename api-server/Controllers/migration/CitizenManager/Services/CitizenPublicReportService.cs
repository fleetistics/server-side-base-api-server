using db_model.DemoAccounts;
using api_server.DemoAccounts;
using System.Text.RegularExpressions;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using db_model.CitizenManager;
using db_model.Companies;
using db_model.FleetManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.CitizenManager
{
	/// <summary>A form that is on, found by the key of its link.</summary>
	public sealed record OpenReportForm(int Id, int CompanyId, string CompanyName, string Title, string? Introduction);

	/// <summary>A photo already written to the store, with the size it has there.</summary>
	public sealed record StoredReportPhoto(string FileName, long SizeBytes);

	/// <summary>What people who are not signed in can do: open a company's form and send a report. The company comes from the key alone.</summary>
	public interface ICitizenPublicReportService
	{
		/// <summary>Null for a key that is malformed or unknown, and for a form that is off: the caller cannot tell which.</summary>
		Task<OpenReportForm?> FindAsync(string key, CancellationToken cancellationToken);
		/// <summary>The answer already given for this report; null when it was not saved yet.</summary>
		Task<CitizenPublicReceiptDto?> SavedAsync(int companyId, Guid submissionId, CancellationToken cancellationToken);
		/// <summary>
		/// Saves a checked report with its photos in one transaction. The photos belong to the case afterwards; when this report was already saved, or
		/// nothing was saved, they are deleted.
		/// </summary>
		Task<CitizenPublicReceiptDto> SaveAsync(OpenReportForm form, CitizenPublicReportDto report, IReadOnlyList<StoredReportPhoto> photos, CancellationToken cancellationToken);
		void Delete(IEnumerable<StoredReportPhoto> photos);
	}

	public sealed partial class CitizenPublicReportService(IRepository repository, ICompanySettingsService settings, IIncidentFileStore store,
		CitizenReportLimits limits, IServiceProvider services, TimeProvider time, ILogger<CitizenPublicReportService> logger) : ICitizenPublicReportService
	{
		private const string RefPrefix = "cr-";

		[GeneratedRegex(@"^[0-9a-f]{48}\z")]
		private static partial Regex KeyForm();

		public async Task<OpenReportForm?> FindAsync(string key, CancellationToken cancellationToken)
		{
			if (!KeyForm().IsMatch(key)) return null;
			var form = await repository.GetQueryable<CitizenReportForm>(f => f.Key == key && f.IsOn).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (form == null) return null;
			// The form of a demo company that is not running is like no form at all.
			if (await repository.GetQueryable<DemoAccount>(d => d.CompanyId == form.CompanyId && d.StateId != DemoState.Ready).AnyAsync(cancellationToken)) return null;
			var name = await repository.GetQueryable<Company>(c => c.Id == form.CompanyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			return new OpenReportForm(form.Id, form.CompanyId, name, form.Title, form.Introduction);
		}

		public async Task<CitizenPublicReceiptDto?> SavedAsync(int companyId, Guid submissionId, CancellationToken cancellationToken)
		{
			var saved = await repository.GetQueryable<CitizenReportSubmission>(s => s.CompanyId == companyId && s.SubmissionId == submissionId)
				.AsNoTracking().Select(s => new { s.CaseId, s.ReceiptQueued }).SingleOrDefaultAsync(cancellationToken);
			if (saved == null) return null;
			var number = await repository.GetQueryable<CitizenCase>(c => c.Id == saved.CaseId).AsNoTracking().Select(c => new { c.Year, c.Number }).SingleAsync(cancellationToken);
			return new CitizenPublicReceiptDto { CaseNumber = CitizenCaseCreation.NumberOf(number.Year, number.Number), ReceiptQueued = saved.ReceiptQueued };
		}

		public async Task<CitizenPublicReceiptDto> SaveAsync(OpenReportForm form, CitizenPublicReportDto report, IReadOnlyList<StoredReportPhoto> photos,
			CancellationToken cancellationToken)
		{
			var keep = false;
			try
			{
				var zone = AuditLogRules.ZoneOf(await settings.GetTimeZoneIdAsync(form.CompanyId, cancellationToken));
				bool? receiptAllowed = null;
				var (answer, saved) = await StockTransactions.RunAsync<(CitizenPublicReceiptDto, bool)>(repository, async () =>
				{
					// Of two equal sendings the second waits here and then finds the first one's case.
					await CitizenCaseCreation.LockNumberingAsync(repository, form.CompanyId, cancellationToken);
					if (await SavedAsync(form.CompanyId, report.SubmissionId!.Value, cancellationToken) is { } earlier) return ((earlier, false), false);

					var now = time.GetUtcNow().UtcDateTime;
					var row = CitizenCaseCreation.Check(CaseOf(report), nameRequired: false, [])!;
					row.SourceId = CitizenSource.Web;
					await CitizenCaseCreation.InsertAsync(repository, row, form.CompanyId, now, zone, cancellationToken);
					repository.Create(new CitizenCaseEvent { CaseId = row.Id, TypeId = CitizenEventType.Created, Date = now });
					for (var i = 0; i < photos.Count; i++)
					{
						var name = $"Photo {i + 1}.jpg";
						repository.Create(new CitizenCaseFile
						{
							CaseId = row.Id, KindId = IncidentFileKind.Photo, FileName = photos[i].FileName, OriginalName = name, ContentType = "image/jpeg",
							SizeBytes = photos[i].SizeBytes, CreationDate = now,
						});
						repository.Create(new CitizenCaseEvent { CaseId = row.Id, TypeId = CitizenEventType.File, Note = name, Date = now });
					}

					var number = CitizenCaseCreation.NumberOf(row.Year, row.Number);
					var queued = false;
					if (report.WantsReceipt && row.ReporterEmail is { } email && services.GetService<EmailOutboxWriter>() != null)
					{
						// Counted once, also when the transaction is run again.
						// Nothing is sent for a demo company.
						receiptAllowed ??= !await DemoCompanies.IsDemoAsync(repository, form.CompanyId, cancellationToken) && limits.TryCountReceipt(email);
						if (receiptAllowed == true) queued = Queue(email, number, form.CompanyName);
					}
					repository.Create(new CitizenReportSubmission
					{
						CompanyId = form.CompanyId, SubmissionId = report.SubmissionId.Value, CaseId = row.Id, ReceiptQueued = queued, CreationDate = now,
					});
					await repository.SaveAsync(cancellationToken);
					return ((new CitizenPublicReceiptDto { CaseNumber = number, ReceiptQueued = queued }, true), true);
				}, cancellationToken);
				keep = saved;
				return answer;
			}
			catch (Exception e) when (photos.Count > 0)
			{
				// The commit's answer may be what was lost. Only rows that are certainly absent let the files go.
				try
				{
					repository.DbContext.ChangeTracker.Clear();
					var first = photos[0].FileName;
					keep = await repository.GetQueryable<CitizenCaseFile>(f => f.FileName == first).AsNoTracking().AnyAsync(CancellationToken.None);
				}
				catch (Exception check)
				{
					keep = true;
					logger.LogError(check, "Unknown whether a public report was saved; its files are kept");
					throw;
				}
				if (keep && await SavedAsync(form.CompanyId, report.SubmissionId!.Value, CancellationToken.None) is { } saved)
				{
					logger.LogWarning(e, "A public report was saved although saving reported an error");
					return saved;
				}
				throw;
			}
			finally
			{
				if (!keep) Delete(photos);
			}
		}

		public void Delete(IEnumerable<StoredReportPhoto> photos)
		{
			foreach (var photo in photos)
			{
				try
				{
					store.Delete(photo.FileName);
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					logger.LogError(e, "Could not delete the case file {FileName}", photo.FileName);
				}
			}
		}

		internal static CitizenCaseCreateDto CaseOf(CitizenPublicReportDto report) => new()
		{
			CategoryCode = report.CategoryCode, SubCode = report.SubCode, Description = report.Description, Location = report.Location,
			Latitude = report.Latitude, Longitude = report.Longitude, IsAnonymous = report.IsAnonymous, ReporterName = report.ReporterName,
			ReporterEmail = report.ReporterEmail, ReporterPhone = report.ReporterPhone,
		};

		/// <summary>The receipt: the case number and the company, nothing the sender typed.</summary>
		private bool Queue(string email, string number, string company)
		{
			var name = string.Concat(company.Select(c => char.IsControl(c) ? ' ' : c));
			try
			{
				services.GetRequiredService<INotificationSender>().CreateEmail(repository, new EmailMessage
				{
					To = email, ToName = "", Subject = $"Your report {number}",
					Text = $"{name} has logged your report.\n\nCase number: {number}\n\nDo not reply to this email.",
					Ref = RefPrefix + Guid.NewGuid().ToString("N"),
				});
				return true;
			}
			// An address the outbox refuses, before anything was added. It is not logged.
			catch (ArgumentException)
			{
				return false;
			}
		}
	}
}
