using System.Text.Json;
using api_server.Controllers.Menu.Services;
using api_server.Controllers.MenuEditor.Services;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.CustomerDocumentation;
using db_model.PortalAdminDocumentation;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.CustomerDocumentation
{
	/// <summary>Why a customer documentation call did not finish. The name is the error <c>code</c> sent to the client.</summary>
	public enum CustomerDocumentationOutcome
	{
		/// <summary>It worked.</summary>
		Done,
		/// <summary>The caller's company is not a SiteOwner.</summary>
		SiteOwnerOnly,
		/// <summary>The page does not exist, is not present in the code, or is a Portal Admin, SiteOwner-level or documentation page.</summary>
		PageNotFound,
		/// <summary>An item is too long or a list has too many items; see <see cref="CustomerDocumentationResult{T}.Errors"/>.</summary>
		ValidationFailed,
		/// <summary>The guidance was changed by someone else (or the version is missing or stale); reload and try again.</summary>
		ConcurrencyConflict,
	}

	/// <summary>The result of a customer documentation call. <c>Errors</c> is set for <see cref="CustomerDocumentationOutcome.ValidationFailed"/>.</summary>
	public sealed record CustomerDocumentationResult<T>(CustomerDocumentationOutcome Outcome, T? Value = default, IDictionary<string, string[]>? Errors = null)
	{
		public static CustomerDocumentationResult<T> Ok(T value) => new(CustomerDocumentationOutcome.Done, value);
		public static CustomerDocumentationResult<T> Fail(CustomerDocumentationOutcome outcome, IDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
	}

	public interface ICustomerDocumentationService
	{
		/// <summary>Every customer-visible page with its guidance, ordered by path, and whether the caller may edit. Open to any caller; never includes Portal Admin or SiteOwner-level pages.</summary>
		Task<CustomerDocumentationDto> ListAsync(int callerCompanyId, CancellationToken cancellationToken);

		/// <summary>
		/// Creates or replaces the guidance of a customer page. <c>SiteOwnerOnly</c>, then <c>PageNotFound</c>, then <c>ValidationFailed</c>, then <c>ConcurrencyConflict</c>
		/// (existing guidance and the version is missing, unparsable or stale; or a concurrent create/save won). The capabilities of an existing row are kept.
		/// </summary>
		Task<CustomerDocumentationResult<CustomerPageDocDto>> UpsertAsync(int callerCompanyId, int callerUserId, int applicationPageId, UpsertCustomerPageDocDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The guidance of the screens a customer can see. A page is customer-documentable when it is in the portal application, present in the code, not SiteOwner-level,
	/// not under <c>portal-admin/</c>, and not the documentation page itself.
	/// </summary>
	public sealed class CustomerDocumentationService : ICustomerDocumentationService
	{
		private const string DocumentationPath = "support-training/documentation";

		public CustomerDocumentationService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		private sealed class Row
		{
			public int ApplicationPageId { get; set; }
			public string Path { get; set; } = default!;
			public string? Title { get; set; }
			public string? Description { get; set; }
			public bool HasDoc { get; set; }
			public string? Overview { get; set; }
			public string? StepsJson { get; set; }
			public string? Tips { get; set; }
			public DateOnly? ReviewedAt { get; set; }
			public DateTime? LatestUpdate { get; set; }
		}

		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		/// <summary>The customer-documentable pages left-joined with their guidance, in one query.</summary>
		private IQueryable<Row> Pages() =>
			from p in mRepository.GetQueryable<ApplicationPage>(p =>
				p.ClientApplicationId == MenuEditorService.PortalClientApplicationId
				&& p.CodeSyncState == PageSyncState.Present
				&& p.CompanyPermissionLevelId != CompanyPermissionLevel.SiteOwner
				&& !p.Path.StartsWith("portal-admin/")
				&& p.Path != DocumentationPath).AsNoTracking()
			join d0 in mRepository.GetQueryable<ApplicationPageDoc>().AsNoTracking() on p.Id equals d0.ApplicationPageId into docs
			from d in docs.DefaultIfEmpty()
			select new Row
			{
				ApplicationPageId = p.Id, Path = p.Path, Title = p.Title, Description = p.Description,
				HasDoc = d != null, Overview = d!.Overview, StepsJson = d.StepsJson, Tips = d.Tips, ReviewedAt = d.ReviewedAt, LatestUpdate = d != null ? d.LatestUpdate : null,
			};

		private static string[] ReadList(string? json) => string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];

		private static CustomerPageDocDto ToDto(Row r) => new()
		{
			ApplicationPageId = r.ApplicationPageId, Path = r.Path, Route = MenuTreeBuilder.PageUrl(r.Path), Title = r.Title, Description = r.Description,
			HasDoc = r.HasDoc, Overview = r.Overview, Steps = ReadList(r.StepsJson), Tips = r.Tips, ReviewedAt = r.ReviewedAt,
			Version = r.HasDoc && r.LatestUpdate is { } stamp ? DateTime.SpecifyKind(stamp, DateTimeKind.Utc).Ticks.ToString() : null,
		};

		public async Task<CustomerDocumentationDto> ListAsync(int callerCompanyId, CancellationToken cancellationToken)
		{
			var canEdit = await IsSiteOwnerAsync(callerCompanyId, cancellationToken);
			var rows = await Pages().OrderBy(r => r.Path).ThenBy(r => r.ApplicationPageId).ToListAsync(cancellationToken);
			return new CustomerDocumentationDto { CanEdit = canEdit, Pages = rows.Select(ToDto).ToList() };
		}

		public async Task<CustomerDocumentationResult<CustomerPageDocDto>> UpsertAsync(int callerCompanyId, int callerUserId, int applicationPageId, UpsertCustomerPageDocDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return CustomerDocumentationResult<CustomerPageDocDto>.Fail(CustomerDocumentationOutcome.SiteOwnerOnly);
			if (!await Pages().AnyAsync(r => r.ApplicationPageId == applicationPageId, cancellationToken)) return CustomerDocumentationResult<CustomerPageDocDto>.Fail(CustomerDocumentationOutcome.PageNotFound);

			var errors = new Dictionary<string, string[]>();
			var overview = string.IsNullOrWhiteSpace(request.Overview) ? null : request.Overview.Trim();
			if (overview is { Length: > CustomerDocumentationLimits.OverviewMax }) errors["Overview"] = [$"The overview can be at most {CustomerDocumentationLimits.OverviewMax} characters."];
			var tips = string.IsNullOrWhiteSpace(request.Tips) ? null : request.Tips.Trim();
			if (tips is { Length: > CustomerDocumentationLimits.TipsMax }) errors["Tips"] = [$"The tip can be at most {CustomerDocumentationLimits.TipsMax} characters."];
			var steps = CleanSteps(request.Steps, errors);
			if (errors.Count > 0) return CustomerDocumentationResult<CustomerPageDocDto>.Fail(CustomerDocumentationOutcome.ValidationFailed, errors);

			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var row = await mRepository.GetQueryable<ApplicationPageDoc>(d => d.ApplicationPageId == applicationPageId).SingleOrDefaultAsync(cancellationToken);
			var reviewedAt = request.ReviewedAt ?? DateOnly.FromDateTime(mTime.GetUtcNow().UtcDateTime);
			var stepsJson = JsonSerializer.Serialize(steps);
			try
			{
				if (row == null)
				{
					// No guidance yet: the version is ignored. A concurrent create of the same page hits the primary key (below).
					mRepository.Create(new ApplicationPageDoc
					{
						ApplicationPageId = applicationPageId, Overview = overview, CapabilitiesJson = "[]", StepsJson = stepsJson, Tips = tips, ReviewedAt = reviewedAt, UpdatedByUserId = callerUserId,
					});
				}
				else
				{
					if (!long.TryParse(request.Version, out var ticks) || ticks != DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc).Ticks)
						return CustomerDocumentationResult<CustomerPageDocDto>.Fail(CustomerDocumentationOutcome.ConcurrencyConflict);
					// The version read is the token the UPDATE is checked against: a save over a newer row throws. CapabilitiesJson stays as it is.
					db.Entry(row).Property(d => d.LatestUpdate).OriginalValue = new DateTime(ticks, DateTimeKind.Utc);
					row.Overview = overview;
					row.StepsJson = stepsJson;
					row.Tips = tips;
					row.ReviewedAt = reviewedAt;
					row.UpdatedByUserId = callerUserId;
				}
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return CustomerDocumentationResult<CustomerPageDocDto>.Fail(CustomerDocumentationOutcome.ConcurrencyConflict);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				db.ChangeTracker.Clear();
				return CustomerDocumentationResult<CustomerPageDocDto>.Fail(CustomerDocumentationOutcome.ConcurrencyConflict);
			}
			db.ChangeTracker.Clear();
			var saved = await Pages().Where(r => r.ApplicationPageId == applicationPageId).SingleAsync(cancellationToken);
			return CustomerDocumentationResult<CustomerPageDocDto>.Ok(ToDto(saved));
		}

		/// <summary>Trims each step, drops empty ones, then checks the step length and the count. Problems are added to <paramref name="errors"/> under <c>Steps</c>.</summary>
		private static List<string> CleanSteps(string[] items, Dictionary<string, string[]> errors)
		{
			var clean = items.Select(i => i?.Trim() ?? "").Where(i => i.Length > 0).ToList();
			var problems = new List<string>();
			if (clean.Count > CustomerDocumentationLimits.StepsMax) problems.Add($"Use at most {CustomerDocumentationLimits.StepsMax} step items.");
			if (clean.Any(i => i.Length > CustomerDocumentationLimits.ItemMax)) problems.Add($"Each step can be at most {CustomerDocumentationLimits.ItemMax} characters.");
			if (problems.Count > 0) errors["Steps"] = problems.ToArray();
			return clean;
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
