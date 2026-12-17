using System.Text.Json;
using api_server.Controllers.Menu.Services;
using api_server.Controllers.MenuEditor.Services;
using db_model.AppStructure;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.PortalAdminDocumentation;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.PortalAdminDocumentation
{
	/// <summary>Why a documentation call did not finish. The name is the error <c>code</c> sent to the client.</summary>
	public enum PortalAdminDocumentationOutcome
	{
		/// <summary>It worked.</summary>
		Done,
		/// <summary>The caller's company is not a SiteOwner.</summary>
		SiteOwnerOnly,
		/// <summary>The page does not exist, is not a Portal Admin page, or is no longer present in the code.</summary>
		PageNotFound,
		/// <summary>An item is too long or a list has too many items; see <see cref="PortalAdminDocumentationResult{T}.Errors"/>.</summary>
		ValidationFailed,
		/// <summary>The guidance was changed by someone else (or the version is missing or stale); reload and try again.</summary>
		ConcurrencyConflict,
	}

	/// <summary>The result of a documentation call. <c>Errors</c> is set for <see cref="PortalAdminDocumentationOutcome.ValidationFailed"/>.</summary>
	public sealed record PortalAdminDocumentationResult<T>(PortalAdminDocumentationOutcome Outcome, T? Value = default, IDictionary<string, string[]>? Errors = null)
	{
		public static PortalAdminDocumentationResult<T> Ok(T value) => new(PortalAdminDocumentationOutcome.Done, value);
		public static PortalAdminDocumentationResult<T> Fail(PortalAdminDocumentationOutcome outcome, IDictionary<string, string[]>? errors = null) => new(outcome, default, errors);
	}

	public interface IPortalAdminDocumentationService
	{
		/// <summary>Every Portal Admin page with its guidance (pages without guidance have <c>HasDoc</c> false), ordered by path. <c>SiteOwnerOnly</c> when the caller's company is not a SiteOwner.</summary>
		Task<PortalAdminDocumentationResult<List<PortalAdminPageDocDto>>> ListAsync(int callerCompanyId, CancellationToken cancellationToken);

		/// <summary>
		/// Creates or replaces the guidance of a page. <c>SiteOwnerOnly</c>, then <c>PageNotFound</c>, then <c>ValidationFailed</c>, then <c>ConcurrencyConflict</c>
		/// (existing guidance and the version is missing, unparsable or stale; or a concurrent create/save won).
		/// </summary>
		Task<PortalAdminDocumentationResult<PortalAdminPageDocDto>> UpsertAsync(int callerCompanyId, int callerUserId, int applicationPageId, UpsertPortalAdminPageDocDto request, CancellationToken cancellationToken);

		/// <summary>
		/// The guidance Ask Bart may use, keyed by route, for the screens in <paramref name="visibleRoutes"/> (the caller's own menu). Never throws for an empty list: it answers an empty dictionary.
		/// Access rule: a Portal Admin page (SiteOwner level, or path under <c>portal-admin/</c>) is included only when the caller's company is a SiteOwner, with its documentation link even when
		/// it has no guidance yet. Any other page is included when it has a guidance row, or when <c>/support-training/documentation</c> is among the visible routes (then with a link to that page, except
		/// for the documentation page itself); its overview and steps are filled only when it has guidance. Routes not starting with "/" are ignored.
		/// </summary>
		Task<IReadOnlyDictionary<string, BartPageGuidance>> GetBartGuidanceAsync(int callerCompanyId, IReadOnlyCollection<string> visibleRoutes, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The authored guidance of the Portal Admin screens (SiteOwner only). A page counts as Portal Admin when it is in the portal application, present in the code,
	/// and is either SiteOwner-level or under <c>portal-admin/</c>.
	/// </summary>
	public sealed class PortalAdminDocumentationService : IPortalAdminDocumentationService
	{
		public PortalAdminDocumentationService(IRepository repository, TimeProvider time)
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
			public string? KbItemKey { get; set; }
			public bool HasDoc { get; set; }
			public string? Overview { get; set; }
			public string? CapabilitiesJson { get; set; }
			public string? StepsJson { get; set; }
			public DateOnly? ReviewedAt { get; set; }
			public DateTime? LatestUpdate { get; set; }
		}

		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		/// <summary>The Portal Admin pages left-joined with their guidance, in one query.</summary>
		private IQueryable<Row> Pages() =>
			from p in mRepository.GetQueryable<ApplicationPage>(p =>
				p.ClientApplicationId == MenuEditorService.PortalClientApplicationId
				&& p.CodeSyncState == PageSyncState.Present
				&& (p.CompanyPermissionLevelId == CompanyPermissionLevel.SiteOwner || p.Path.StartsWith("portal-admin/"))).AsNoTracking()
			join d0 in mRepository.GetQueryable<ApplicationPageDoc>().AsNoTracking() on p.Id equals d0.ApplicationPageId into docs
			from d in docs.DefaultIfEmpty()
			select new Row
			{
				ApplicationPageId = p.Id, Path = p.Path, Title = p.Title, Description = p.Description, KbItemKey = p.KbItemKey,
				HasDoc = d != null, Overview = d!.Overview, CapabilitiesJson = d.CapabilitiesJson, StepsJson = d.StepsJson, ReviewedAt = d.ReviewedAt, LatestUpdate = d != null ? d.LatestUpdate : null,
			};

		private static string[] ReadList(string? json) => string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];

		private static PortalAdminPageDocDto ToDto(Row r) => new()
		{
			ApplicationPageId = r.ApplicationPageId, Path = r.Path, Route = MenuTreeBuilder.PageUrl(r.Path), Title = r.Title, Description = r.Description, KbItemKey = r.KbItemKey,
			HasDoc = r.HasDoc, Overview = r.Overview, Capabilities = ReadList(r.CapabilitiesJson), Steps = ReadList(r.StepsJson), ReviewedAt = r.ReviewedAt,
			Version = r.HasDoc && r.LatestUpdate is { } stamp ? DateTime.SpecifyKind(stamp, DateTimeKind.Utc).Ticks.ToString() : null,
		};

		public async Task<PortalAdminDocumentationResult<List<PortalAdminPageDocDto>>> ListAsync(int callerCompanyId, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return PortalAdminDocumentationResult<List<PortalAdminPageDocDto>>.Fail(PortalAdminDocumentationOutcome.SiteOwnerOnly);
			var rows = await Pages().OrderBy(r => r.Path).ThenBy(r => r.ApplicationPageId).ToListAsync(cancellationToken);
			return PortalAdminDocumentationResult<List<PortalAdminPageDocDto>>.Ok(rows.Select(ToDto).ToList());
		}

		public async Task<PortalAdminDocumentationResult<PortalAdminPageDocDto>> UpsertAsync(int callerCompanyId, int callerUserId, int applicationPageId, UpsertPortalAdminPageDocDto request, CancellationToken cancellationToken)
		{
			if (!await IsSiteOwnerAsync(callerCompanyId, cancellationToken)) return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Fail(PortalAdminDocumentationOutcome.SiteOwnerOnly);
			if (!await Pages().AnyAsync(r => r.ApplicationPageId == applicationPageId, cancellationToken)) return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Fail(PortalAdminDocumentationOutcome.PageNotFound);

			var errors = new Dictionary<string, string[]>();
			var overview = string.IsNullOrWhiteSpace(request.Overview) ? null : request.Overview.Trim();
			if (overview is { Length: > PortalAdminDocumentationLimits.OverviewMax }) errors["Overview"] = [$"The overview can be at most {PortalAdminDocumentationLimits.OverviewMax} characters."];
			var capabilities = Clean(request.Capabilities, "Capabilities", "capability", PortalAdminDocumentationLimits.CapabilitiesMax, errors);
			var steps = Clean(request.Steps, "Steps", "step", PortalAdminDocumentationLimits.StepsMax, errors);
			if (errors.Count > 0) return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Fail(PortalAdminDocumentationOutcome.ValidationFailed, errors);

			var db = mRepository.DbContext;
			db.ChangeTracker.Clear();
			var row = await mRepository.GetQueryable<ApplicationPageDoc>(d => d.ApplicationPageId == applicationPageId).SingleOrDefaultAsync(cancellationToken);
			var reviewedAt = request.ReviewedAt ?? DateOnly.FromDateTime(mTime.GetUtcNow().UtcDateTime);
			var capabilitiesJson = JsonSerializer.Serialize(capabilities);
			var stepsJson = JsonSerializer.Serialize(steps);
			try
			{
				if (row == null)
				{
					// No guidance yet: the version is ignored. A concurrent create of the same page hits the primary key (below).
					mRepository.Create(new ApplicationPageDoc
					{
						ApplicationPageId = applicationPageId, Overview = overview, CapabilitiesJson = capabilitiesJson, StepsJson = stepsJson, ReviewedAt = reviewedAt, UpdatedByUserId = callerUserId,
					});
				}
				else
				{
					if (!long.TryParse(request.Version, out var ticks) || ticks != DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc).Ticks)
						return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Fail(PortalAdminDocumentationOutcome.ConcurrencyConflict);
					// The version read is the token the UPDATE is checked against: a save over a newer row throws.
					db.Entry(row).Property(d => d.LatestUpdate).OriginalValue = new DateTime(ticks, DateTimeKind.Utc);
					row.Overview = overview;
					row.CapabilitiesJson = capabilitiesJson;
					row.StepsJson = stepsJson;
					row.ReviewedAt = reviewedAt;
					row.UpdatedByUserId = callerUserId;
				}
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Fail(PortalAdminDocumentationOutcome.ConcurrencyConflict);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				db.ChangeTracker.Clear();
				return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Fail(PortalAdminDocumentationOutcome.ConcurrencyConflict);
			}
			db.ChangeTracker.Clear();
			var saved = await Pages().Where(r => r.ApplicationPageId == applicationPageId).SingleAsync(cancellationToken);
			return PortalAdminDocumentationResult<PortalAdminPageDocDto>.Ok(ToDto(saved));
		}


		public async Task<IReadOnlyDictionary<string, BartPageGuidance>> GetBartGuidanceAsync(int callerCompanyId, IReadOnlyCollection<string> visibleRoutes, CancellationToken cancellationToken)
		{
			var empty = new Dictionary<string, BartPageGuidance>();
			var routes = new HashSet<string>(visibleRoutes.Where(r => r.StartsWith('/')));
			// A caller who can open the customer documentation page gets a link to it for their other screens.
			var customerDocs = routes.Contains("/support-training/documentation");
			if (routes.Count == 0) return empty;
			// "/" is the index page; "/x/y" is the page x/y or x/y/index.
			var candidates = new HashSet<string>();
			foreach (var route in routes)
			{
				if (route == "/") { candidates.Add("index"); continue; }
				var path = route.Trim('/');
				candidates.Add(path);
				candidates.Add(path + "/index");
			}
			var candidateList = candidates.ToList();
			var rows = await (
				from p in mRepository.GetQueryable<ApplicationPage>(p => p.ClientApplicationId == MenuEditorService.PortalClientApplicationId && p.CodeSyncState == PageSyncState.Present && candidateList.Contains(p.Path)).AsNoTracking()
				join d0 in mRepository.GetQueryable<ApplicationPageDoc>().AsNoTracking() on p.Id equals d0.ApplicationPageId into docs
				from d in docs.DefaultIfEmpty()
				select new { p.Path, p.CompanyPermissionLevelId, HasDoc = d != null, d!.Overview, d.StepsJson }).ToListAsync(cancellationToken);
			if (rows.Count == 0) return empty;
			var isSiteOwner = await IsSiteOwnerAsync(callerCompanyId, cancellationToken);
			var result = new Dictionary<string, BartPageGuidance>();
			foreach (var r in rows)
			{
				var route = MenuTreeBuilder.PageUrl(r.Path);
				if (!routes.Contains(route)) continue;
				var portalAdmin = r.CompanyPermissionLevelId == CompanyPermissionLevel.SiteOwner || r.Path.StartsWith("portal-admin/", StringComparison.Ordinal);
				if (portalAdmin && !isSiteOwner) continue;
				var docRoute = portalAdmin ? "/portal-admin/documentation?page=" + Uri.EscapeDataString(r.Path)
					: customerDocs && r.Path != "support-training/documentation" ? "/support-training/documentation?page=" + Uri.EscapeDataString(r.Path)
					: null;
				if (!portalAdmin && !r.HasDoc && docRoute == null) continue;
				result[route] = new BartPageGuidance(r.HasDoc ? r.Overview : null, r.HasDoc ? ReadList(r.StepsJson) : [], docRoute);
			}
			return result;
		}

		/// <summary>Trims each item, drops empty ones, then checks the item length and the count. Problems are added to <paramref name="errors"/> under <paramref name="field"/>.</summary>
		private static List<string> Clean(string[] items, string field, string noun, int maxCount, Dictionary<string, string[]> errors)
		{
			var clean = items.Select(i => i?.Trim() ?? "").Where(i => i.Length > 0).ToList();
			var problems = new List<string>();
			if (clean.Count > maxCount) problems.Add($"Use at most {maxCount} {noun} items.");
			if (clean.Any(i => i.Length > PortalAdminDocumentationLimits.ItemMax)) problems.Add($"Each {noun} can be at most {PortalAdminDocumentationLimits.ItemMax} characters.");
			if (problems.Count > 0) errors[field] = problems.ToArray();
			return clean;
		}

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
