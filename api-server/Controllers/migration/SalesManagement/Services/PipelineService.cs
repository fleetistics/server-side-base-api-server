using api_server.Controllers.Contacts.Dto;
using api_server.Controllers.Contacts.Services;
using db_model.Companies;
using db_model.Contacts;
using db_model.SalesManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.SalesManagement
{
	public interface IPipelineService
	{
		Task<PipelineListDto> ListAsync(int companyId, int userId, PipelineListQuery query, CancellationToken cancellationToken);
		Task<PipelineSummaryDto> SummaryAsync(int companyId, int userId, PipelineSummaryQuery query, CancellationToken cancellationToken);
		/// <summary>PipelineEntryNotFound (also another company's entry, or one whose company the caller cannot see).</summary>
		Task<SalesResult<PipelineEntryDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		/// <summary>NoCompany, CompanyNotFound, UserNotFound or AlreadyInPipeline on failure.</summary>
		Task<SalesResult<PipelineEntryDto>> CreateAsync(int companyId, int userId, PipelineEntryCreateDto request, CancellationToken cancellationToken);
		/// <summary>NoCompany, PipelineEntryNotFound or PipelineEntryChanged on failure.</summary>
		Task<SalesResult<PipelineEntryDto>> UpdateAsync(int companyId, int userId, int id, PipelineEntryPutDto request, CancellationToken cancellationToken);
		/// <summary>The board move: the stage only, no Version, the last move wins.</summary>
		Task<SalesResult<PipelineStageMovedDto>> MoveAsync(int companyId, int userId, int id, short stageId, CancellationToken cancellationToken);
		/// <summary>Removes the entry only; the company, its activities and its opportunities stay.</summary>
		Task<SalesResult<bool>> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The sales pipeline of the caller's company. Reads join the Contacts tables (never copied) behind the Contacts privacy rule; the only write into Contacts is
	/// <see cref="IContactsService.CreateCompanyAsync"/>, inside one transaction with the new entry. Nothing runs outside a request.
	/// </summary>
	public sealed class PipelineService : IPipelineService
	{
		public PipelineService(IRepository repository, IContactsService contacts, TimeProvider time)
		{
			mRepository = repository;
			mContacts = contacts;
			mTime = time;
		}

		private sealed class Row
		{
			public int Id { get; set; }
			public int CompanyId { get; set; }
			public string CompanyName { get; set; } = default!;
			public string? City { get; set; }
			public int? ContactUserId { get; set; }
			public string? ContactName { get; set; }
			public string? ContactTitle { get; set; }
			public string? ContactEmail { get; set; }
			public string? ContactPhone { get; set; }
			public int? FleetVehicles { get; set; }
			public int? OwnerUserId { get; set; }
			public string? OwnerName { get; set; }
			public short? LeadSourceId { get; set; }
			public string? LeadSourceName { get; set; }
			public short StageId { get; set; }
			public short TemperatureId { get; set; }
			public decimal EstimatedValue { get; set; }
			public string? Notes { get; set; }
			public DateTime? LastContactAt { get; set; }
			public DateTime CreationDate { get; set; }
			public DateTime LatestUpdate { get; set; }
		}

		/// <summary>One statement: the entries of the owner whose company the caller may see, with the Contacts facts. The names have one expression, used for display, search and sort.</summary>
		private IQueryable<Row> Rows(int owner, int userId)
		{
			var infos = mRepository.GetQueryable<CompanyInfo>().AsNoTracking();
			var users = mRepository.GetQueryable<User>().AsNoTracking();
			var userInfos = mRepository.GetQueryable<UserInfo>().AsNoTracking();
			var locations = mRepository.GetQueryable<CompanyLocation>().AsNoTracking();
			var activities = mRepository.GetQueryable<Activity>().AsNoTracking();
			return from e in mRepository.GetQueryable<PipelineEntry>(e => e.OwnerCompanyId == owner).AsNoTracking()
				   join l in SalesVisibility.Links(mRepository, owner, userId) on e.CompanyId equals l.ContactCompanyId
				   join c in mRepository.GetQueryable<Company>().AsNoTracking() on e.CompanyId equals c.Id
				   join i in infos on c.Id equals i.CompanyId into infoJoin
				   from i in infoJoin.DefaultIfEmpty()
				   join p in users on i.PrimaryContactUserId equals (int?)p.Id into pJoin
				   from p in pJoin.DefaultIfEmpty()
				   join pi in userInfos on (int?)p.Id equals (int?)pi.UserId into piJoin
				   from pi in piJoin.DefaultIfEmpty()
				   join am in users on i.AccountManagerUserId equals (int?)am.Id into amJoin
				   from am in amJoin.DefaultIfEmpty()
				   join ls in mRepository.GetQueryable<LeadSource>().AsNoTracking() on i.LeadSourceId equals (short?)ls.Id into lsJoin
				   from ls in lsJoin.DefaultIfEmpty()
				   select new Row
				   {
					   Id = e.Id,
					   CompanyId = c.Id,
					   CompanyName = c.Name,
					   City = locations.Where(x => x.CompanyId == c.Id && x.IsJobSite).OrderBy(x => x.Id).Select(x => x.City).FirstOrDefault(),
					   ContactUserId = p == null ? null : p.Id,
					   ContactName = p == null ? null
						   : ((pi.FirstName ?? "") + " " + (pi.LastName ?? "")).Trim() != "" ? ((pi.FirstName ?? "") + " " + (pi.LastName ?? "")).Trim()
						   : p.DisplayName != "" ? p.DisplayName : p.UserName,
					   ContactTitle = pi == null ? null : pi.Title,
					   ContactEmail = p == null ? null : p.Email,
					   ContactPhone = p == null ? null : p.Phone,
					   FleetVehicles = i == null ? null : i.FleetVehicles,
					   OwnerUserId = am == null ? null : am.Id,
					   OwnerName = am == null ? null : am.DisplayName != "" ? am.DisplayName : am.UserName,
					   LeadSourceId = ls == null ? null : ls.Id,
					   LeadSourceName = ls == null ? null : ls.Name,
					   StageId = e.StageId,
					   TemperatureId = e.TemperatureId,
					   EstimatedValue = e.EstimatedValue,
					   Notes = e.Notes,
					   LastContactAt = activities.Where(a => a.OwnerCompanyId == owner && a.CompanyId == c.Id && a.StatusId == ActivityStatus.Completed && (a.OwnerUserId == null || a.OwnerUserId == userId))
						   .Max(a => (DateTime?)(a.CompletedAt ?? a.StartAt)),
					   CreationDate = e.CreationDate,
					   LatestUpdate = e.LatestUpdate,
				   };
		}

		private static IQueryable<Row> Filter(IQueryable<Row> rows, string? search, int? ownerUserId)
		{
			if (ownerUserId is { } o) rows = rows.Where(r => r.OwnerUserId == o);
			if (SalesRules.SearchTerm(search) is { } t)
				rows = rows.Where(r => EF.Functions.Collate(r.CompanyName, "default").ToLower().Contains(t) || (r.ContactName != null && EF.Functions.Collate(r.ContactName, "default").ToLower().Contains(t))
					|| (r.City != null && EF.Functions.Collate(r.City, "default").ToLower().Contains(t)) || (r.LeadSourceName != null && EF.Functions.Collate(r.LeadSourceName, "default").ToLower().Contains(t)));
			return rows;
		}

		private static IOrderedQueryable<Row> Order<TKey>(IQueryable<Row> rows, System.Linq.Expressions.Expression<Func<Row, TKey>> key, bool desc) =>
			desc ? rows.OrderByDescending(key) : rows.OrderBy(key);

		public async Task<PipelineListDto> ListAsync(int companyId, int userId, PipelineListQuery query, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new PipelineListDto { Items = [], TotalMatching = 0, Page = query.Page, PageSize = query.PageSize };
			var rows = Filter(Rows(companyId, userId), query.Search, query.OwnerUserId);
			if (query.StageId is { } s) rows = rows.Where(r => r.StageId == s);
			var total = await rows.CountAsync(cancellationToken);
			var d = query.Descending;
			var ordered = (query.Sort ?? "company") switch
			{
				"contact" => Order(rows, r => r.ContactName, d),
				"stage" => Order(rows, r => r.StageId, d),
				"temperature" => Order(rows, r => r.TemperatureId, d),
				"value" => Order(rows, r => r.EstimatedValue, d),
				"fleet" => Order(rows, r => r.FleetVehicles, d),
				"owner" => Order(rows, r => r.OwnerName, d),
				"source" => Order(rows, r => r.LeadSourceName, d),
				"lastContact" => Order(rows, r => r.LastContactAt, d),
				"added" => Order(rows, r => r.CreationDate, d),
				_ => Order(rows, r => r.CompanyName, d),
			};
			var page = await ordered.ThenBy(r => r.Id).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			return new PipelineListDto { Items = page.Select(r => ToDto(r, false)).ToList(), TotalMatching = total, Page = query.Page, PageSize = query.PageSize };
		}

		public async Task<PipelineSummaryDto> SummaryAsync(int companyId, int userId, PipelineSummaryQuery query, CancellationToken cancellationToken)
		{
			var groups = new List<(short StageId, int Count, decimal Value, int Hot)>();
			if (companyId != CompanyConsts.PublicCompanyId)
			{
				var rows = Filter(Rows(companyId, userId), query.Search, query.OwnerUserId);
				var found = await rows.GroupBy(r => r.StageId)
					.Select(g => new { StageId = g.Key, Count = g.Count(), Value = g.Sum(r => r.EstimatedValue), Hot = g.Count(r => r.TemperatureId == PipelineTemperature.Hot) })
					.ToListAsync(cancellationToken);
				groups = found.Select(g => (g.StageId, g.Count, g.Value, g.Hot)).ToList();
			}
			short[] all = [PipelineStage.Prospect, PipelineStage.Lead, PipelineStage.Customer, PipelineStage.Inactive];
			var stages = all.Select(id => groups.FirstOrDefault(g => g.StageId == id)).Zip(all, (g, id) => new PipelineStageTotalDto { StageId = id, Count = g.Count, Value = g.Value }).ToList();
			bool open(short id) => id == PipelineStage.Prospect || id == PipelineStage.Lead;
			return new PipelineSummaryDto
			{
				InPipeline = groups.Sum(g => g.Count),
				OpenValue = groups.Where(g => open(g.StageId)).Sum(g => g.Value),
				HotLeads = groups.Where(g => open(g.StageId)).Sum(g => g.Hot),
				ActiveCustomers = groups.Where(g => g.StageId == PipelineStage.Customer).Sum(g => g.Count),
				Stages = stages,
			};
		}

		public async Task<SalesResult<PipelineEntryDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.PipelineEntryNotFound);
			var row = await Rows(companyId, userId).Where(r => r.Id == id).SingleOrDefaultAsync(cancellationToken);
			return row == null ? SalesResult<PipelineEntryDto>.Fail(SalesOutcome.PipelineEntryNotFound) : SalesResult<PipelineEntryDto>.Ok(ToDto(row, true));
		}

		public async Task<SalesResult<PipelineEntryDto>> CreateAsync(int companyId, int userId, PipelineEntryCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.NoCompany);
			var db = mRepository.DbContext;
			int entryId = 0;
			if (request.CompanyId is { } existing)
			{
				if (!await SalesVisibility.Links(mRepository, companyId, userId).AnyAsync(l => l.ContactCompanyId == existing, cancellationToken))
					return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.CompanyNotFound);
				try
				{
					var entry = NewEntry(companyId, existing, request);
					mRepository.Create(entry);
					await mRepository.SaveAsync(cancellationToken);
					entryId = entry.Id;
				}
				catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && SalesRules.MapConstraint(pg) is { } outcome)
				{
					db.ChangeTracker.Clear();
					return SalesResult<PipelineEntryDto>.Fail(outcome);
				}
			}
			else
			{
				var n = request.NewCompany!;
				if (n.OwnerUserId is { } owner && !await IsMemberAsync(companyId, owner, cancellationToken))
					return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.UserNotFound);
				var contactFirst = SalesRules.Normalize(n.ContactFirstName);
				var city = SalesRules.Normalize(n.City);
				var body = new SaveContactCompanyDto
				{
					Name = n.Name!.Trim(),
					TypeId = CompanyType.Customer,
					AccountManagerUserId = n.OwnerUserId,
					FleetVehicles = n.FleetVehicles,
					LeadSourceId = n.LeadSourceId,
					IsPrivate = false,
					Locations = city == null ? null : [new ContactLocationDto { City = city, IsJobSite = true }],
					PrimaryContact = contactFirst == null ? null : new SaveContactPersonDto
					{
						FirstName = contactFirst,
						LastName = SalesRules.Normalize(n.ContactLastName),
						Title = SalesRules.Normalize(n.ContactTitle),
						Email = SalesRules.Normalize(n.ContactEmail),
						Phone = SalesRules.Normalize(n.ContactPhone),
						LeadSourceId = n.LeadSourceId,
					},
				};
				// One transaction around the four saves of the Contacts service and the entry. The block may run again (execution strategy), hence the cleared tracker and the rebuilt request.
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					var made = await mContacts.CreateCompanyAsync(companyId, userId, body, cancellationToken);
					// D2: Contacts no longer refuses a new company; the only refusal left (the account manager) is stopped by the UserNotFound pre-check above.
					if (made.Outcome != ContactOutcome.Done || made.Value == null) throw new InvalidOperationException($"Contacts refused the new company: {made.Message}");
					var entry = NewEntry(companyId, made.Value.Id, request);
					mRepository.Create(entry);
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
					entryId = entry.Id;
				});
			}
			db.ChangeTracker.Clear();
			return await GetAsync(companyId, userId, entryId, cancellationToken);
		}

		public async Task<SalesResult<PipelineEntryDto>> UpdateAsync(int companyId, int userId, int id, PipelineEntryPutDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.NoCompany);
			var db = mRepository.DbContext;
			var links = SalesVisibility.Links(mRepository, companyId, userId);
			var row = await mRepository.GetQueryable<PipelineEntry>(e => e.Id == id && e.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == e.CompanyId)).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.PipelineEntryNotFound);
			if (!SalesRules.TryParseVersion(request.Version, out var ticks) || DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc).Ticks != ticks)
				return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.PipelineEntryChanged);
			row.StageId = request.StageId;
			row.TemperatureId = request.TemperatureId;
			row.EstimatedValue = request.EstimatedValue ?? 0m;
			row.Notes = SalesRules.Normalize(request.Notes);
			try
			{
				await mRepository.SaveAsync(cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return SalesResult<PipelineEntryDto>.Fail(SalesOutcome.PipelineEntryChanged);
			}
			db.ChangeTracker.Clear();
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		public async Task<SalesResult<PipelineStageMovedDto>> MoveAsync(int companyId, int userId, int id, short stageId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<PipelineStageMovedDto>.Fail(SalesOutcome.NoCompany);
			var links = SalesVisibility.Links(mRepository, companyId, userId);
			var target = mRepository.GetQueryable<PipelineEntry>(e => e.Id == id && e.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == e.CompanyId));
			// A single statement that touches only the stage; the trigger moves LatestUpdate. No Version: the last move wins.
			var changed = await target.ExecuteUpdateAsync(s => s.SetProperty(e => e.StageId, stageId), cancellationToken);
			if (changed == 0) return SalesResult<PipelineStageMovedDto>.Fail(SalesOutcome.PipelineEntryNotFound);
			var latest = await mRepository.GetQueryable<PipelineEntry>(e => e.Id == id).AsNoTracking().Select(e => e.LatestUpdate).SingleAsync(cancellationToken);
			return SalesResult<PipelineStageMovedDto>.Ok(new PipelineStageMovedDto { Id = id, StageId = stageId, Version = SalesRules.Version(latest) });
		}

		public async Task<SalesResult<bool>> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<bool>.Fail(SalesOutcome.NoCompany);
			var links = SalesVisibility.Links(mRepository, companyId, userId);
			var removed = await mRepository.GetQueryable<PipelineEntry>(e => e.Id == id && e.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == e.CompanyId)).ExecuteDeleteAsync(cancellationToken);
			return removed == 0 ? SalesResult<bool>.Fail(SalesOutcome.PipelineEntryNotFound) : SalesResult<bool>.Ok(true);
		}

		private PipelineEntry NewEntry(int ownerCompanyId, int companyId, PipelineEntryCreateDto d) => new()
		{
			OwnerCompanyId = ownerCompanyId,
			CompanyId = companyId,
			StageId = d.StageId,
			TemperatureId = d.TemperatureId,
			EstimatedValue = d.EstimatedValue ?? 0m,
			Notes = SalesRules.Normalize(d.Notes),
			CreationDate = mTime.GetUtcNow().UtcDateTime,
		};

		/// <summary>An active member of the company, as Contacts counts them.</summary>
		private async Task<bool> IsMemberAsync(int companyId, int memberUserId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == memberUserId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking().AnyAsync(cancellationToken);

		private static PipelineEntryDto ToDto(Row r, bool withNotes) => new()
		{
			Id = r.Id, CompanyId = r.CompanyId, CompanyName = r.CompanyName, City = r.City,
			ContactUserId = r.ContactUserId, ContactName = r.ContactName, ContactTitle = r.ContactTitle, ContactEmail = r.ContactEmail, ContactPhone = r.ContactPhone,
			FleetVehicles = r.FleetVehicles, OwnerUserId = r.OwnerUserId, OwnerName = r.OwnerName, LeadSourceId = r.LeadSourceId, LeadSourceName = r.LeadSourceName,
			StageId = r.StageId, TemperatureId = r.TemperatureId, EstimatedValue = r.EstimatedValue, Notes = withNotes ? r.Notes : null,
			LastContactAt = r.LastContactAt, CreationDate = r.CreationDate, Version = SalesRules.Version(r.LatestUpdate),
		};

		private readonly IRepository mRepository;
		private readonly IContactsService mContacts;
		private readonly TimeProvider mTime;
	}
}
