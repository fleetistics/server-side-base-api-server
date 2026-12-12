using db_model.BillingManagement;
using db_model.Companies;
using db_model.SalesManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.SalesManagement
{
	public interface IOpportunitiesService
	{
		Task<OpportunityListDto> ListAsync(int companyId, int userId, OpportunityListQuery query, CancellationToken cancellationToken);
		/// <summary>All of the caller's opportunities, not filtered by search or tab. Zero counts for the public company.</summary>
		Task<OpportunitySummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>NoCompany, CompanyNotFound, UserNotFound or ProductNotFound on failure.</summary>
		Task<SalesResult<OpportunityDto>> CreateAsync(int companyId, int userId, OpportunityCreateDto request, CancellationToken cancellationToken);
		/// <summary>NoCompany, OpportunityNotFound, CompanyNotFound, UserNotFound, ProductNotFound or OpportunityChanged on failure.</summary>
		Task<SalesResult<OpportunityDto>> UpdateAsync(int companyId, int userId, int id, OpportunityPutDto request, CancellationToken cancellationToken);
		/// <summary>The stage select in the table row: stage and ClosedAt only, no Version, the last change wins.</summary>
		Task<SalesResult<OpportunityStageChangedDto>> ChangeStageAsync(int companyId, int userId, int id, short stageId, CancellationToken cancellationToken);
		/// <summary>Only while the stage is Qualification (OpportunityNotDeletable otherwise).</summary>
		Task<SalesResult<bool>> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	/// <summary>The sales opportunities of the caller's company. Every query is scoped to OwnerCompanyId and the Contacts visibility rule. Nothing runs outside a request.</summary>
	public sealed class OpportunitiesService : IOpportunitiesService
	{
		public OpportunitiesService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		private sealed class Row
		{
			public int Id { get; set; }
			public string Name { get; set; } = default!;
			public int CompanyId { get; set; }
			public string CompanyName { get; set; } = default!;
			public bool IsPipelineLead { get; set; }
			public short StageId { get; set; }
			public int Probability { get; set; }
			public decimal Amount { get; set; }
			public DateOnly CloseDate { get; set; }
			public int OwnerUserId { get; set; }
			public string OwnerName { get; set; } = default!;
			public DateTime? ClosedAt { get; set; }
			public DateTime CreationDate { get; set; }
			public DateTime LatestUpdate { get; set; }
		}

		private IQueryable<Row> Rows(int owner, int userId)
		{
			var entries = mRepository.GetQueryable<PipelineEntry>(e => e.OwnerCompanyId == owner).AsNoTracking();
			return from o in mRepository.GetQueryable<Opportunity>(o => o.OwnerCompanyId == owner).AsNoTracking()
			join l in SalesVisibility.Links(mRepository, owner, userId) on o.CompanyId equals l.ContactCompanyId
			join c in mRepository.GetQueryable<Company>().AsNoTracking() on o.CompanyId equals c.Id
			join s in mRepository.GetQueryable<OpportunityStage>().AsNoTracking() on o.StageId equals s.Id
			join u in mRepository.GetQueryable<User>().AsNoTracking() on o.OwnerUserId equals u.Id
			select new Row
			{
				Id = o.Id,
				Name = o.Name,
				CompanyId = c.Id,
				CompanyName = c.Name,
				IsPipelineLead = entries.Any(e => e.CompanyId == o.CompanyId && (e.StageId == PipelineStage.Prospect || e.StageId == PipelineStage.Lead)),
				StageId = o.StageId,
				Probability = s.Probability,
				Amount = o.Amount,
				CloseDate = o.CloseDate,
				OwnerUserId = u.Id,
				OwnerName = u.DisplayName != "" ? u.DisplayName : u.UserName,
				ClosedAt = o.ClosedAt,
				CreationDate = o.CreationDate,
				LatestUpdate = o.LatestUpdate,
			};
		}

		private static IOrderedQueryable<Row> Order<TKey>(IQueryable<Row> rows, System.Linq.Expressions.Expression<Func<Row, TKey>> key, bool desc) =>
			desc ? rows.OrderByDescending(key) : rows.OrderBy(key);

		public async Task<OpportunityListDto> ListAsync(int companyId, int userId, OpportunityListQuery query, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new OpportunityListDto { Items = [], TotalMatching = 0, Page = query.Page, PageSize = query.PageSize };
			var rows = Rows(companyId, userId);
			rows = (query.Tab ?? "open") switch
			{
				"won" => rows.Where(r => r.StageId == OpportunityStage.ClosedWon),
				"lost" => rows.Where(r => r.StageId == OpportunityStage.ClosedLost),
				"all" => rows,
				_ => rows.Where(r => r.StageId < OpportunityStage.ClosedWon),
			};
			if (SalesRules.SearchTerm(query.Search) is { } t)
				rows = rows.Where(r => EF.Functions.Collate(r.Name, "default").ToLower().Contains(t) || EF.Functions.Collate(r.CompanyName, "default").ToLower().Contains(t) || EF.Functions.Collate(r.OwnerName, "default").ToLower().Contains(t));
			var total = await rows.CountAsync(cancellationToken);
			var d = query.Descending;
			var ordered = (query.Sort ?? "closeDate") switch
			{
				"name" => Order(rows, r => r.Name, d),
				"company" => Order(rows, r => r.CompanyName, d),
				"stage" => Order(rows, r => r.StageId, d),
				"probability" => Order(rows, r => r.Probability, d),
				"amount" => Order(rows, r => r.Amount, d),
				"owner" => Order(rows, r => r.OwnerName, d),
				_ => Order(rows, r => r.CloseDate, d),
			};
			var page = await ordered.ThenBy(r => r.Id).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			var products = await ProductsOfAsync(page.Select(r => r.Id).ToList(), cancellationToken);
			return new OpportunityListDto
			{
				Items = page.Select(r => ToDto(r, products.GetValueOrDefault(r.Id) ?? [])).ToList(),
				TotalMatching = total,
				Page = query.Page,
				PageSize = query.PageSize,
			};
		}

		public async Task<OpportunitySummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var groups = new List<(short StageId, int Count, decimal Amount, decimal Weighted)>();
			if (companyId != CompanyConsts.PublicCompanyId)
			{
				var found = await Rows(companyId, userId).GroupBy(r => new { r.StageId, r.Probability })
					.Select(g => new { g.Key.StageId, Count = g.Count(), Amount = g.Sum(r => r.Amount), Weighted = g.Sum(r => r.Amount * r.Probability) })
					.ToListAsync(cancellationToken);
				groups = found.Select(g => (g.StageId, g.Count, g.Amount, g.Weighted)).ToList();
			}
			var open = groups.Where(g => g.StageId < OpportunityStage.ClosedWon).ToList();
			var won = groups.Where(g => g.StageId == OpportunityStage.ClosedWon).Sum(g => g.Count);
			var lost = groups.Where(g => g.StageId == OpportunityStage.ClosedLost).Sum(g => g.Count);
			return new OpportunitySummaryDto
			{
				OpenCount = open.Sum(g => g.Count),
				OpenValue = open.Sum(g => g.Amount),
				WeightedValue = decimal.Round(open.Sum(g => g.Weighted) / 100m, 2),
				WonCount = won,
				LostCount = lost,
				AllCount = groups.Sum(g => g.Count),
				WinRate = won + lost == 0 ? null : decimal.Round((decimal)won / (won + lost), 4),
			};
		}

		public async Task<SalesResult<OpportunityDto>> CreateAsync(int companyId, int userId, OpportunityCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<OpportunityDto>.Fail(SalesOutcome.NoCompany);
			var db = mRepository.DbContext;
			var refs = await CheckRefsAsync(companyId, userId, request, [], cancellationToken);
			if (refs != SalesOutcome.Done) return SalesResult<OpportunityDto>.Fail(refs);
			var now = mTime.GetUtcNow().UtcDateTime;
			var row = new Opportunity
			{
				OwnerCompanyId = companyId,
				CompanyId = request.CompanyId,
				Name = request.Name!.Trim(),
				StageId = request.StageId,
				Amount = request.Amount ?? 0m,
				CloseDate = request.CloseDate!.Value,
				OwnerUserId = request.OwnerUserId ?? userId,
				ClosedAt = IsClosed(request.StageId) ? now : null,
				CreationDate = now,
			};
			var wanted = request.ProductIds ?? [];
			// The row and its links in one transaction (the link has no navigation, so the row is saved first to get its Id).
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				row.Id = 0;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				mRepository.Create(row);
				await mRepository.SaveAsync(cancellationToken);
				foreach (var productId in wanted) mRepository.Create(new Opportunity2Product { OpportunityId = row.Id, ProductId = productId });
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			var id = row.Id;
			db.ChangeTracker.Clear();
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		public async Task<SalesResult<OpportunityDto>> UpdateAsync(int companyId, int userId, int id, OpportunityPutDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<OpportunityDto>.Fail(SalesOutcome.NoCompany);
			var db = mRepository.DbContext;
			var failure = SalesOutcome.Done;
			try
			{
				await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
				{
					db.ChangeTracker.Clear();
					failure = SalesOutcome.Done;
					await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
					var links = SalesVisibility.Links(mRepository, companyId, userId);
					var row = await mRepository.GetQueryable<Opportunity>(o => o.Id == id && o.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == o.CompanyId)).AsTracking().SingleOrDefaultAsync(cancellationToken);
					if (row == null) { failure = SalesOutcome.OpportunityNotFound; return; }
					var linked = await mRepository.GetQueryable<Opportunity2Product>(p => p.OpportunityId == id).AsNoTracking().Select(p => p.ProductId).ToListAsync(cancellationToken);
					failure = await CheckRefsAsync(companyId, userId, request, linked, cancellationToken);
					if (failure != SalesOutcome.Done) return;
					if (!SalesRules.TryParseVersion(request.Version, out var ticks) || DateTime.SpecifyKind(row.LatestUpdate, DateTimeKind.Utc).Ticks != ticks)
					{
						failure = SalesOutcome.OpportunityChanged;
						return;
					}
					row.Name = request.Name!.Trim();
					row.CompanyId = request.CompanyId;
					row.StageId = request.StageId;
					row.Amount = request.Amount ?? 0m;
					row.CloseDate = request.CloseDate!.Value;
					row.OwnerUserId = request.OwnerUserId ?? row.OwnerUserId;
					// Q-2: the first ClosedAt is kept from one closed stage to the other; cleared on reopen.
					row.ClosedAt = IsClosed(row.StageId) ? row.ClosedAt ?? mTime.GetUtcNow().UtcDateTime : null;
					// A change of the products alone must still move this row's LatestUpdate (the trigger).
					db.Entry(row).Property(o => o.Name).IsModified = true;
					var wanted = request.ProductIds ?? [];
					var removed = linked.Except(wanted).ToList();
					if (removed.Count > 0) await mRepository.GetQueryable<Opportunity2Product>(p => p.OpportunityId == id && removed.Contains(p.ProductId)).ExecuteDeleteAsync(cancellationToken);
					foreach (var productId in wanted.Except(linked)) mRepository.Create(new Opportunity2Product { OpportunityId = id, ProductId = productId });
					await mRepository.SaveAsync(cancellationToken);
					await transaction.CommitAsync(cancellationToken);
				});
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return SalesResult<OpportunityDto>.Fail(SalesOutcome.OpportunityChanged);
			}
			db.ChangeTracker.Clear();
			if (failure != SalesOutcome.Done) return SalesResult<OpportunityDto>.Fail(failure);
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		public async Task<SalesResult<OpportunityStageChangedDto>> ChangeStageAsync(int companyId, int userId, int id, short stageId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<OpportunityStageChangedDto>.Fail(SalesOutcome.NoCompany);
			var links = SalesVisibility.Links(mRepository, companyId, userId);
			var target = mRepository.GetQueryable<Opportunity>(o => o.Id == id && o.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == o.CompanyId));
			var now = mTime.GetUtcNow().UtcDateTime;
			// Both columns change in one statement, so the closed check constraint holds. Closed keeps the first ClosedAt (Q-2).
			var changed = IsClosed(stageId)
				? await target.ExecuteUpdateAsync(s => s.SetProperty(o => o.StageId, stageId).SetProperty(o => o.ClosedAt, o => o.ClosedAt ?? now), cancellationToken)
				: await target.ExecuteUpdateAsync(s => s.SetProperty(o => o.StageId, stageId).SetProperty(o => o.ClosedAt, (DateTime?)null), cancellationToken);
			if (changed == 0) return SalesResult<OpportunityStageChangedDto>.Fail(SalesOutcome.OpportunityNotFound);
			var after = await (from o in mRepository.GetQueryable<Opportunity>(o => o.Id == id).AsNoTracking()
							   join s in mRepository.GetQueryable<OpportunityStage>().AsNoTracking() on o.StageId equals s.Id
							   select new { o.StageId, s.Probability, o.ClosedAt, o.LatestUpdate }).SingleAsync(cancellationToken);
			return SalesResult<OpportunityStageChangedDto>.Ok(new OpportunityStageChangedDto
			{
				Id = id, StageId = after.StageId, Probability = after.Probability, ClosedAt = after.ClosedAt, Version = SalesRules.Version(after.LatestUpdate),
			});
		}

		public async Task<SalesResult<bool>> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return SalesResult<bool>.Fail(SalesOutcome.NoCompany);
			var links = SalesVisibility.Links(mRepository, companyId, userId);
			var scope = mRepository.GetQueryable<Opportunity>(o => o.Id == id && o.OwnerCompanyId == companyId && links.Any(l => l.ContactCompanyId == o.CompanyId));
			var removed = await scope.Where(o => o.StageId == OpportunityStage.Qualification).ExecuteDeleteAsync(cancellationToken);
			if (removed > 0) return SalesResult<bool>.Ok(true);
			// Only on the failure path: one more read decides between 404 and 409.
			return await scope.AnyAsync(cancellationToken)
				? SalesResult<bool>.Fail(SalesOutcome.OpportunityNotDeletable)
				: SalesResult<bool>.Fail(SalesOutcome.OpportunityNotFound);
		}

		private async Task<SalesResult<OpportunityDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var row = await Rows(companyId, userId).Where(r => r.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return SalesResult<OpportunityDto>.Fail(SalesOutcome.OpportunityNotFound);
			var products = await ProductsOfAsync([id], cancellationToken);
			return SalesResult<OpportunityDto>.Ok(ToDto(row, products.GetValueOrDefault(id) ?? []));
		}

		/// <summary>Company (404), owner user (404), then products (400), in the contract's order. <paramref name="alreadyLinked"/> products stay allowed even when inactive (Q-4).</summary>
		private async Task<SalesOutcome> CheckRefsAsync(int companyId, int userId, OpportunityWriteDto request, List<int> alreadyLinked, CancellationToken cancellationToken)
		{
			if (!await SalesVisibility.Links(mRepository, companyId, userId).AnyAsync(l => l.ContactCompanyId == request.CompanyId, cancellationToken)) return SalesOutcome.CompanyNotFound;
			if (request.OwnerUserId is { } owner && !await IsMemberAsync(companyId, owner, cancellationToken)) return SalesOutcome.UserNotFound;
			var ids = request.ProductIds ?? [];
			if (ids.Count > 0)
			{
				var ok = await mRepository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && ids.Contains(p.Id) && (p.IsActive || alreadyLinked.Contains(p.Id)))
					.AsNoTracking().CountAsync(cancellationToken);
				if (ok != ids.Count) return SalesOutcome.ProductNotFound;
			}
			return SalesOutcome.Done;
		}

		private async Task<bool> IsMemberAsync(int companyId, int memberUserId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == memberUserId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking().AnyAsync(cancellationToken);

		/// <summary>One query for the products of a page of opportunities, in the order they were added.</summary>
		private async Task<Dictionary<int, List<OpportunityProductDto>>> ProductsOfAsync(List<int> ids, CancellationToken cancellationToken)
		{
			if (ids.Count == 0) return [];
			var links = await (from l in mRepository.GetQueryable<Opportunity2Product>(l => ids.Contains(l.OpportunityId)).AsNoTracking()
							   join p in mRepository.GetQueryable<Product>().AsNoTracking() on l.ProductId equals p.Id
							   orderby l.Id
							   select new { l.OpportunityId, p.Id, p.Sku, p.Name }).ToListAsync(cancellationToken);
			return links.GroupBy(l => l.OpportunityId).ToDictionary(g => g.Key, g => g.Select(l => new OpportunityProductDto { ProductId = l.Id, Sku = l.Sku, Name = l.Name }).ToList());
		}

		private static bool IsClosed(short stageId) => stageId == OpportunityStage.ClosedWon || stageId == OpportunityStage.ClosedLost;

		private static OpportunityDto ToDto(Row r, List<OpportunityProductDto> products) => new()
		{
			Id = r.Id, Name = r.Name, CompanyId = r.CompanyId, CompanyName = r.CompanyName, IsPipelineLead = r.IsPipelineLead, StageId = r.StageId, Probability = r.Probability,
			Amount = r.Amount, CloseDate = r.CloseDate, OwnerUserId = r.OwnerUserId, OwnerName = r.OwnerName, Products = products, ClosedAt = r.ClosedAt,
			CreationDate = r.CreationDate, Version = SalesRules.Version(r.LatestUpdate),
		};

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
