using System.Security.Cryptography;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Jobs;
using db_model.CitizenManager;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CitizenManager
{
	public enum ReportFormOutcome { Done, Invalid, NotFound, Changed }

	public sealed record ReportFormResult(ReportFormOutcome Outcome, CitizenReportFormDto? Form = null, IDictionary<string, string[]>? Errors = null);

	/// <summary>The staff side of the company's public report form.</summary>
	public interface ICitizenReportFormService
	{
		Task<CitizenReportFormDto> GetAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>The first save makes the row and its link.</summary>
		Task<ReportFormResult> SaveAsync(int companyId, int userId, CitizenReportFormSaveDto request, CancellationToken cancellationToken);
		/// <summary>A new link; the old one stops at once.</summary>
		Task<ReportFormResult> NewLinkAsync(int companyId, int userId, CitizenReportLinkDto request, CancellationToken cancellationToken);
	}

	public sealed class CitizenReportFormService(IRepository repository, TimeProvider time) : ICitizenReportFormService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the changes of the report form. The second key is the company id.</summary>
		private const int LockClass = 0x43524654; // "CRFT"
		private const string DefaultTitle = "Report a Problem";

		private static string NewKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));

		public async Task<CitizenReportFormDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var name = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			var row = await repository.GetQueryable<CitizenReportForm>(f => f.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			return new CitizenReportFormDto
			{
				CompanyName = name, IsOn = row?.IsOn ?? false, Title = row?.Title ?? DefaultTitle, Introduction = row?.Introduction,
				Key = row?.Key, Version = row == null ? null : WorkOrderRules.Version(row.LatestUpdate),
			};
		}

		public Task<ReportFormResult> SaveAsync(int companyId, int userId, CitizenReportFormSaveDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var title = JobText.Clean(request.Title);
			var introduction = JobText.Clean(request.Introduction);
			if (request.IsOn == null) errors["IsOn"] = ["Say whether the form is on."];
			if (title == null) errors["Title"] = ["Enter the title."];
			else if (title.Length > CitizenReportFormLimits.Title) errors["Title"] = [$"At most {CitizenReportFormLimits.Title} characters."];
			if (introduction?.Length > CitizenReportFormLimits.Introduction) errors["Introduction"] = [$"At most {CitizenReportFormLimits.Introduction:N0} characters."];
			if (errors.Count > 0) return Task.FromResult(new ReportFormResult(ReportFormOutcome.Invalid, Errors: errors));

			return ChangeAsync(companyId, userId, request.Version, needsRow: false, row =>
			{
				row.IsOn = request.IsOn!.Value;
				row.Title = title!;
				row.Introduction = introduction;
			}, cancellationToken);
		}

		public Task<ReportFormResult> NewLinkAsync(int companyId, int userId, CitizenReportLinkDto request, CancellationToken cancellationToken) =>
			ChangeAsync(companyId, userId, request.Version, needsRow: true, row => row.Key = NewKey(), cancellationToken);

		/// <summary>One change on the version the user saw; without a row the version is empty.</summary>
		private async Task<ReportFormResult> ChangeAsync(int companyId, int userId, string? version, bool needsRow, Action<CitizenReportForm> change, CancellationToken cancellationToken)
		{
			var seen = string.IsNullOrWhiteSpace(version) ? null : version.Trim();
			var outcome = await StockTransactions.RunAsync(repository, async () =>
			{
				await repository.DbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var row = await repository.GetQueryable<CitizenReportForm>(f => f.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
				if (row == null && needsRow) return (ReportFormOutcome.NotFound, false);
				if ((row == null ? null : WorkOrderRules.Version(row.LatestUpdate)) != seen) return (ReportFormOutcome.Changed, false);
				var isNew = row == null;
				row ??= new CitizenReportForm { CompanyId = companyId, Title = DefaultTitle, Key = NewKey() };
				change(row);
				row.ChangedByUserId = userId;
				row.ChangedDate = time.GetUtcNow().UtcDateTime;
				if (isNew) repository.Create(row);
				await repository.SaveAsync(cancellationToken);
				return (ReportFormOutcome.Done, true);
			}, cancellationToken);
			return outcome == ReportFormOutcome.Done ? new(outcome, await GetAsync(companyId, cancellationToken)) : new(outcome);
		}
	}
}
