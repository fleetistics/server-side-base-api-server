using db_model.Assets;
using db_model.FleetManagement;
using db_model.UserManagement;
using api_server.CompanySettings;
using api_server.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum IncidentOutcome
	{
		Done,
		/// <summary>There is no such incident in the caller's company.</summary>
		IncidentNotFound,
		AssetNotFound,
		DriverNotMember,
		/// <summary>With the new asset the caller would no longer see the incident.</summary>
		AssetLosesView,
		/// <summary>With the new driver the caller would no longer see the incident.</summary>
		DriverLosesView,
		DateInFuture,
		/// <summary>The Version sent is not the incident's.</summary>
		IncidentChanged,
	}

	public sealed record IncidentResult(IncidentOutcome Outcome, IncidentDto? Value = null);

	public sealed record IncidentQuery(string? Search, short? TypeId, short? StatusId, string? Sort, bool Descending, string? Show = null);

	public interface IIncidentsService
	{
		Task<IncidentPageDto> ListAsync(int companyId, int userId, IncidentQuery query, int page, int pageSize, CancellationToken cancellationToken);
		Task<IncidentSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<IncidentResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<IncidentResult> CreateAsync(int companyId, int userId, IncidentCreateDto request, CancellationToken cancellationToken);
		Task<IncidentResult> PatchAsync(int companyId, int userId, int id, IncidentPatchDto request, CancellationToken cancellationToken);
	}

	/// <summary>The incidents of a company. Nothing is deleted; every change of status or severity is kept.</summary>
	public sealed class IncidentsService : IIncidentsService
	{
		public IncidentsService(IRepository repository, IIncidentSharesService shares, IOrgAssignmentsService assignments, ICompanySettingsService settings,
			api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<IncidentsService> logger)
		{
			mAccess = access;
			mRepository = repository;
			mShares = shares;
			mAssignments = assignments;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		private sealed class Joined
		{
			public required FleetIncident Incident { get; init; }
			public string? AssetCode { get; init; }
			public string? DriverName { get; init; }
		}

		/// <summary>The incidents a summary figure counts; the list filters by the same condition.</summary>
		private static IQueryable<FleetIncident> Shown(IQueryable<FleetIncident> rows, string? show, DateOnly today)
		{
			var monthStart = new DateOnly(today.Year, today.Month, 1);
			var nextMonth = monthStart.AddMonths(1);
			return show switch
			{
				"open" => rows.Where(i => i.StatusId < IncidentStatus.Resolved),
				"critical" => rows.Where(i => i.StatusId < IncidentStatus.Resolved && i.SeverityId == IncidentSeverity.Critical),
				"injuries" => rows.Where(i => i.StatusId < IncidentStatus.Resolved && i.HasInjuries),
				"month" => rows.Where(i => i.IncidentDate >= monthStart && i.IncidentDate < nextMonth),
				_ => rows,
			};
		}

		private IQueryable<FleetIncident> Records(api_server.OrgAccess.OrgReach reach) =>
			IncidentReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetIncident>(i => i.CompanyId == reach.CompanyId)).AsNoTracking();

		private IQueryable<Joined> Incidents(IQueryable<FleetIncident> incidents) =>
			from i in incidents
			join a in mRepository.GetQueryable<CompanyAsset>().AsNoTracking() on i.CompanyAssetId equals (int?)a.Id into assets
			from a in assets.DefaultIfEmpty()
			join u in mRepository.GetQueryable<User>().AsNoTracking() on i.DriverUserId equals (int?)u.Id into drivers
			from u in drivers.DefaultIfEmpty()
			select new Joined { Incident = i, AssetCode = a == null ? null : a.AssetCode, DriverName = u == null ? null : u.DisplayName };

		public async Task<IncidentPageDto> ListAsync(int companyId, int userId, IncidentQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			await mShares.RefreshAsync(companyId, null, cancellationToken);

			var records = Records(await mAccess.ReachAsync(companyId, userId, cancellationToken));
			if (query.Show != null) records = Shown(records, query.Show, await TodayAsync(companyId, cancellationToken));
			var rows = Incidents(records);
			if (query.TypeId is { } type) rows = rows.Where(r => r.Incident.TypeId == type);
			if (query.StatusId is { } status) rows = rows.Where(r => r.Incident.StatusId == status);
			if (WorkOrderRules.Text(query.Search)?.ToLower() is { } term)
			{
				var types = Enumerable.Range(1, IncidentType.Max).Where(i => IncidentType.Names[i - 1].Contains(term, StringComparison.OrdinalIgnoreCase)).Select(i => (short)i).ToList();
				// The text columns use a nondeterministic collation, which LIKE cannot work with.
				rows = rows.Where(r => EF.Functions.Collate(r.Incident.Code, "default").ToLower().Contains(term)
					|| types.Contains(r.Incident.TypeId)
					|| EF.Functions.Collate(r.Incident.Summary, "default").ToLower().Contains(term)
					|| EF.Functions.Collate(r.Incident.Location, "default").ToLower().Contains(term)
					|| (r.AssetCode != null && EF.Functions.Collate(r.AssetCode, "default").ToLower().Contains(term))
					|| (r.DriverName != null && EF.Functions.Collate(r.DriverName, "default").ToLower().Contains(term)));
			}

			var total = await rows.CountAsync(cancellationToken);
			var items = await Sort(rows, query.Sort, query.Descending).Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize)
				.Select(r => new IncidentRowDto
				{
					Id = r.Incident.Id, Code = r.Incident.Code, TypeId = r.Incident.TypeId, Summary = r.Incident.Summary, AssetId = r.Incident.CompanyAssetId, AssetCode = r.AssetCode,
					DriverName = r.DriverName, SeverityId = r.Incident.SeverityId, StatusId = r.Incident.StatusId, IncidentDate = r.Incident.IncidentDate,
					IncidentTime = r.Incident.IncidentTime, SharedWith = new List<short>(),
				}).ToListAsync(cancellationToken);

			var ids = items.Select(r => r.Id).ToList();
			var shared = await mRepository.GetQueryable<FleetIncidentShare>(s => ids.Contains(s.IncidentId)
					&& (s.StatusId == IncidentShareStatus.Accepted || s.StatusId == IncidentShareStatus.Sent)).AsNoTracking()
				.Select(s => new { s.IncidentId, s.DepartmentId }).Distinct().ToListAsync(cancellationToken);
			var byIncident = shared.ToLookup(s => s.IncidentId, s => s.DepartmentId);
			foreach (var item in items) item.SharedWith = byIncident[item.Id].Order().ToList();
			return new IncidentPageDto { Items = items, TotalMatching = total };
		}

		private IQueryable<Joined> Sort(IQueryable<Joined> rows, string? sort, bool descending)
		{
			var shares = mRepository.GetQueryable<FleetIncidentShare>(s => s.StatusId == IncidentShareStatus.Accepted || s.StatusId == IncidentShareStatus.Sent);
			IOrderedQueryable<Joined>? ordered = sort switch
			{
				// The number grows past four digits, so a longer code of the same year is a later one.
				"incident" => descending
					? rows.OrderByDescending(r => r.Incident.Code.Substring(0, 8)).ThenByDescending(r => r.Incident.Code.Length).ThenByDescending(r => r.Incident.Code)
					: rows.OrderBy(r => r.Incident.Code.Substring(0, 8)).ThenBy(r => r.Incident.Code.Length).ThenBy(r => r.Incident.Code),
				"type" => descending ? rows.OrderByDescending(r => r.Incident.TypeId) : rows.OrderBy(r => r.Incident.TypeId),
				"asset" => descending
					? rows.OrderBy(r => r.AssetCode == null).ThenByDescending(r => r.AssetCode)
					: rows.OrderBy(r => r.AssetCode == null).ThenBy(r => r.AssetCode),
				"driver" => descending
					? rows.OrderBy(r => r.DriverName == null).ThenByDescending(r => r.DriverName)
					: rows.OrderBy(r => r.DriverName == null).ThenBy(r => r.DriverName),
				"severity" => descending ? rows.OrderByDescending(r => r.Incident.SeverityId) : rows.OrderBy(r => r.Incident.SeverityId),
				"status" => descending ? rows.OrderByDescending(r => r.Incident.StatusId) : rows.OrderBy(r => r.Incident.StatusId),
				"shared" => descending
					? rows.OrderByDescending(r => shares.Where(s => s.IncidentId == r.Incident.Id).Select(s => s.DepartmentId).Distinct().Count())
					: rows.OrderBy(r => shares.Where(s => s.IncidentId == r.Incident.Id).Select(s => s.DepartmentId).Distinct().Count()),
				_ => null,
			};
			if (ordered != null) return ordered.ThenByDescending(r => r.Incident.Id);
			// Reported: newest first unless the other direction is asked for.
			return sort == "reported" && !descending
				? rows.OrderBy(r => r.Incident.IncidentDate).ThenBy(r => r.Incident.IncidentTime != null).ThenBy(r => r.Incident.IncidentTime).ThenBy(r => r.Incident.Id)
				: rows.OrderByDescending(r => r.Incident.IncidentDate).ThenByDescending(r => r.Incident.IncidentTime != null).ThenByDescending(r => r.Incident.IncidentTime)
					.ThenByDescending(r => r.Incident.Id);
		}

		public async Task<IncidentSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var records = Records(await mAccess.ReachAsync(companyId, userId, cancellationToken));
			var types = await records.GroupBy(i => i.TypeId).Select(g => new { TypeId = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			return new IncidentSummaryDto
			{
				Total = types.Sum(t => t.Count),
				Open = await Shown(records, "open", today).CountAsync(cancellationToken),
				CriticalOpen = await Shown(records, "critical", today).CountAsync(cancellationToken),
				InjuryOpen = await Shown(records, "injuries", today).CountAsync(cancellationToken),
				ThisMonth = await Shown(records, "month", today).CountAsync(cancellationToken),
				Types = types.Select(t => new IncidentTypeCountDto { TypeId = t.TypeId, Count = t.Count })
					.OrderByDescending(t => t.Count).ThenBy(t => t.TypeId).ToList(),
			};
		}

		public async Task<IncidentResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			await mShares.RefreshAsync(companyId, id, cancellationToken);
			var row = await Incidents(Records(await mAccess.ReachAsync(companyId, userId, cancellationToken))).Where(r => r.Incident.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return new(IncidentOutcome.IncidentNotFound);
			var i = row.Incident;

			var files = await mRepository.GetQueryable<FleetIncidentFile>(f => f.IncidentId == id).AsNoTracking().OrderBy(f => f.Id)
				.Select(f => new IncidentFileDto { Id = f.Id, KindId = f.KindId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes }).ToListAsync(cancellationToken);
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			var history = await (from c in mRepository.GetQueryable<FleetIncidentChange>(c => c.IncidentId == id).AsNoTracking()
				join u in users on c.ChangedByUserId equals u.Id
				orderby c.Id
				select new IncidentChangeDto { KindId = c.KindId, FromId = c.FromId, ToId = c.ToId, UserName = u.DisplayName, ChangedDate = c.ChangedDate }).ToListAsync(cancellationToken);
			var shares = await (from s in mRepository.GetQueryable<FleetIncidentShare>(s => s.IncidentId == id).AsNoTracking()
				join u in users on s.SharedByUserId equals u.Id
				orderby s.Id
				select new IncidentShareDto
				{
					Id = s.Id, DepartmentId = s.DepartmentId, ContactName = s.ContactName, Email = s.Email, Note = s.Note, UserName = u.DisplayName,
					SharedDate = s.SharedDate, StatusId = s.StatusId, Problem = s.Problem,
				}).ToListAsync(cancellationToken);
			var createdBy = await users.Where(u => u.Id == i.CreatedByUserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);

			return new(IncidentOutcome.Done, new IncidentDto
			{
				Id = i.Id, Code = i.Code, TypeId = i.TypeId, Summary = i.Summary, IncidentDate = i.IncidentDate, IncidentTime = i.IncidentTime, SeverityId = i.SeverityId,
				StatusId = i.StatusId, Location = i.Location, Description = i.Description, AssetId = i.CompanyAssetId, AssetCode = row.AssetCode, DriverUserId = i.DriverUserId,
				DriverName = row.DriverName, DriverActive = i.DriverUserId is { } driver ? await mAssignments.IsActiveMemberAsync(companyId, driver, cancellationToken) : null,
				ReportedBy = i.ReportedBy, Witnesses = i.Witnesses, HasThirdParty = i.HasThirdParty, ThirdPartyName = i.ThirdPartyName, ThirdPartyPhone = i.ThirdPartyPhone,
				ThirdPartyInsurance = i.ThirdPartyInsurance, HasInjuries = i.HasInjuries, InjuryDetails = i.InjuryDetails, HasAuthorityReport = i.HasAuthorityReport,
				AuthorityReportNumber = i.AuthorityReportNumber, CreatedByName = createdBy, CreationDate = i.CreationDate, Files = files, History = history, Shares = shares,
				Version = WorkOrderRules.Version(i.LatestUpdate),
			});
		}

		public async Task<IncidentResult> CreateAsync(int companyId, int userId, IncidentCreateDto request, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			if (request.IncidentDate!.Value > today) return new(IncidentOutcome.DateInFuture);
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (request.AssetId is { } assetId && !await AssetExistsAsync(reach, assetId, cancellationToken)) return new(IncidentOutcome.AssetNotFound);
			if (request.DriverUserId is { } driver && !await IsDriverAsync(reach, driver, cancellationToken)) return new(IncidentOutcome.DriverNotMember);

			var id = 0;
			await InTransactionAsync(async () =>
			{
				var number = await NextNumberAsync(companyId, today.Year, cancellationToken);
				var incident = new FleetIncident
				{
					CompanyId = companyId,
					Code = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"INC-{today.Year}-{number:D4}"),
					TypeId = request.TypeId!.Value,
					Summary = request.Summary!.Trim(),
					IncidentDate = request.IncidentDate!.Value,
					IncidentTime = Minutes(request.IncidentTime),
					SeverityId = request.SeverityId ?? IncidentSeverity.Medium,
					StatusId = IncidentStatus.New,
					Location = request.Location!.Trim(),
					Description = request.Description!.Trim(),
					CompanyAssetId = request.AssetId,
					DriverUserId = request.DriverUserId,
					ReportedBy = WorkOrderRules.Text(request.ReportedBy),
					Witnesses = WorkOrderRules.Text(request.Witnesses),
					HasThirdParty = request.HasThirdParty,
					ThirdPartyName = WorkOrderRules.Text(request.ThirdPartyName),
					ThirdPartyPhone = WorkOrderRules.Text(request.ThirdPartyPhone),
					ThirdPartyInsurance = WorkOrderRules.Text(request.ThirdPartyInsurance),
					HasInjuries = request.HasInjuries,
					InjuryDetails = WorkOrderRules.Text(request.InjuryDetails),
					HasAuthorityReport = request.HasAuthorityReport,
					AuthorityReportNumber = WorkOrderRules.Text(request.AuthorityReportNumber),
					CreatedByUserId = userId,
					CreationDate = Now(),
				};
				Normalize(incident);
				mRepository.Create(incident);
				await mRepository.SaveAsync(cancellationToken);
				mRepository.Create(Change(incident.Id, IncidentChangeKind.Created, null, incident.StatusId, userId));
				await mRepository.SaveAsync(cancellationToken);
				id = incident.Id;
				return IncidentOutcome.Done;
			}, cancellationToken);
			mLogger.LogInformation("Incident {IncidentId} of company {CompanyId} was reported", id, companyId);
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		public async Task<IncidentResult> PatchAsync(int companyId, int userId, int id, IncidentPatchDto request, CancellationToken cancellationToken)
		{
			IncidentOutcome outcome;
			try
			{
				outcome = await InTransactionAsync(() => PatchCoreAsync(companyId, userId, id, request, cancellationToken), cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(IncidentOutcome.IncidentChanged);
			}
			return outcome == IncidentOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : new(outcome);
		}

		private async Task<IncidentOutcome> PatchCoreAsync(int companyId, int userId, int id, IncidentPatchDto r, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var i = await IncidentReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetIncident>(x => x.Id == id && x.CompanyId == companyId)).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (i == null) return IncidentOutcome.IncidentNotFound;
			if (WorkOrderRules.Version(i.LatestUpdate) != r.Version!.Trim()) return IncidentOutcome.IncidentChanged;
			var statusBefore = i.StatusId;
			var severityBefore = i.SeverityId;
			var assetBefore = i.CompanyAssetId;
			var driverBefore = i.DriverUserId;

			if (r.IncidentDate.IsSet && r.IncidentDate.Value != i.IncidentDate)
			{
				if (r.IncidentDate.Value > await TodayAsync(companyId, cancellationToken)) return IncidentOutcome.DateInFuture;
				i.IncidentDate = r.IncidentDate.Value;
			}
			if (r.AssetId.IsSet && r.AssetId.Value != i.CompanyAssetId)
			{
				if (r.AssetId.Value is { } assetId && !await AssetExistsAsync(reach, assetId, cancellationToken)) return IncidentOutcome.AssetNotFound;
				i.CompanyAssetId = r.AssetId.Value;
			}
			// Checked only when it changes, so an old incident of someone who left stays editable.
			if (r.DriverUserId.IsSet && r.DriverUserId.Value != i.DriverUserId)
			{
				if (r.DriverUserId.Value is { } driver && !await IsDriverAsync(reach, driver, cancellationToken)) return IncidentOutcome.DriverNotMember;
				i.DriverUserId = r.DriverUserId.Value;
			}
			var assetChanged = i.CompanyAssetId != assetBefore;
			if (!reach.IsAll && (assetChanged || i.DriverUserId != driverBefore))
			{
				// The area's rule on the values the save would leave: nothing is written that takes the incident out of the caller's level.
				var after = mRepository.GetQueryable<FleetIncident>(x => x.Id == id && x.CompanyId == companyId)
					.Select(x => new FleetIncident { CompanyAssetId = i.CompanyAssetId, DriverUserId = i.DriverUserId, CreatedByUserId = x.CreatedByUserId });
				if (!await IncidentReach.Seen(mAccess, reach, after).AnyAsync(cancellationToken)) return assetChanged ? IncidentOutcome.AssetLosesView : IncidentOutcome.DriverLosesView;
			}
			if (r.TypeId.IsSet) i.TypeId = r.TypeId.Value;
			if (r.Summary.IsSet) i.Summary = r.Summary.Value!.Trim();
			if (r.IncidentTime.IsSet) i.IncidentTime = Minutes(r.IncidentTime.Value);
			if (r.SeverityId.IsSet) i.SeverityId = r.SeverityId.Value;
			if (r.StatusId.IsSet) i.StatusId = r.StatusId.Value;
			if (r.Location.IsSet) i.Location = r.Location.Value!.Trim();
			if (r.Description.IsSet) i.Description = r.Description.Value!.Trim();
			if (r.ReportedBy.IsSet) i.ReportedBy = WorkOrderRules.Text(r.ReportedBy.Value);
			if (r.Witnesses.IsSet) i.Witnesses = WorkOrderRules.Text(r.Witnesses.Value);
			if (r.HasThirdParty.IsSet) i.HasThirdParty = r.HasThirdParty.Value;
			if (r.ThirdPartyName.IsSet) i.ThirdPartyName = WorkOrderRules.Text(r.ThirdPartyName.Value);
			if (r.ThirdPartyPhone.IsSet) i.ThirdPartyPhone = WorkOrderRules.Text(r.ThirdPartyPhone.Value);
			if (r.ThirdPartyInsurance.IsSet) i.ThirdPartyInsurance = WorkOrderRules.Text(r.ThirdPartyInsurance.Value);
			if (r.HasInjuries.IsSet) i.HasInjuries = r.HasInjuries.Value;
			if (r.InjuryDetails.IsSet) i.InjuryDetails = WorkOrderRules.Text(r.InjuryDetails.Value);
			if (r.HasAuthorityReport.IsSet) i.HasAuthorityReport = r.HasAuthorityReport.Value;
			if (r.AuthorityReportNumber.IsSet) i.AuthorityReportNumber = WorkOrderRules.Text(r.AuthorityReportNumber.Value);
			Normalize(i);

			if (i.StatusId != statusBefore) mRepository.Create(Change(id, IncidentChangeKind.Status, statusBefore, i.StatusId, userId));
			if (i.SeverityId != severityBefore) mRepository.Create(Change(id, IncidentChangeKind.Severity, severityBefore, i.SeverityId, userId));
			await mRepository.SaveAsync(cancellationToken);
			return IncidentOutcome.Done;
		}

		// An unticked part keeps nothing.
		private static void Normalize(FleetIncident i)
		{
			if (!i.HasThirdParty) i.ThirdPartyName = i.ThirdPartyPhone = i.ThirdPartyInsurance = null;
			if (!i.HasInjuries) i.InjuryDetails = null;
			if (!i.HasAuthorityReport) i.AuthorityReportNumber = null;
		}

		private static TimeOnly? Minutes(TimeOnly? time) => time is { } t ? new TimeOnly(t.Hour, t.Minute) : null;

		private FleetIncidentChange Change(int incidentId, short kind, short? from, short to, int userId) => new()
		{
			IncidentId = incidentId, KindId = kind, FromId = from, ToId = to, ChangedByUserId = userId, ChangedDate = Now(),
		};

		/// <summary>The counter row stays locked until the transaction ends.</summary>
		private async Task<int> NextNumberAsync(int companyId, int year, CancellationToken cancellationToken) =>
			// ToListAsync, not Single: that would wrap the statement in a subquery, which INSERT ... RETURNING cannot be.
			(await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO fleet_incident_counter ("CompanyId", "Year", "LastNumber")
				VALUES ({companyId}, {year}, 1)
				ON CONFLICT ("CompanyId", "Year") DO UPDATE SET "LastNumber" = fleet_incident_counter."LastNumber" + 1
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken)).Single();

		private async Task<IncidentOutcome> InTransactionAsync(Func<Task<IncidentOutcome>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var outcome = IncidentOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				outcome = await work();
				if (outcome == IncidentOutcome.Done) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return outcome;
		}

		// Any asset of the company, a sold one included: an incident may be recorded after the sale.
		private Task<bool> AssetExistsAsync(api_server.OrgAccess.OrgReach reach, int assetId, CancellationToken cancellationToken) =>
			mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.Id == assetId && a.CompanyId == reach.CompanyId)).AsNoTracking().AnyAsync(cancellationToken);

		/// <summary>An active member the caller's level has.</summary>
		private async Task<bool> IsDriverAsync(api_server.OrgAccess.OrgReach reach, int userId, CancellationToken cancellationToken) =>
			await mAssignments.IsActiveMemberAsync(reach.CompanyId, userId, cancellationToken) && await mAccess.SeesPersonAsync(reach, userId, cancellationToken);

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zoneId, mTime.GetUtcNow(), out var known);
			if (!known) mLogger.LogWarning("Time zone {TimeZoneId} of company {CompanyId} is not known on this machine; UTC is used for incidents.", zoneId, companyId);
			return today;
		}

		private DateTime Now() => mTime.GetUtcNow().UtcDateTime;

		private readonly IRepository mRepository;
		private readonly IIncidentSharesService mShares;
		private readonly IOrgAssignmentsService mAssignments;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly ILogger<IncidentsService> mLogger;
	}
}
