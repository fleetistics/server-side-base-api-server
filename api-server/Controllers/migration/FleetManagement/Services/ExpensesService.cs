using api_server.CompanySettings;
using db_model.Assets;
using db_model.FleetManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum ExpenseOutcome
	{
		Done,
		/// <summary>There is no such expense in the caller's company.</summary>
		ExpenseNotFound,
		AssetNotFound,
		/// <summary>A field does not fit the rest of the expense; see Field and Message.</summary>
		Invalid,
		/// <summary>The Version sent is not the expense's.</summary>
		ExpenseChanged,
		ExpenseNotAwaiting,
	}

	public sealed record ExpenseResult(ExpenseOutcome Outcome, ExpenseDto? Value = null, string? Field = null, string? Message = null);

	public sealed record ExpenseQuery(short? StatusId, string? Search, short? CategoryId, int? AssetId, DateOnly? From, DateOnly? To, string? Sort, bool Descending, string? Show = null);

	public interface IExpensesService
	{
		Task<ExpensePageDto> ListAsync(int companyId, int userId, ExpenseQuery query, int page, int pageSize, CancellationToken cancellationToken);
		/// <summary>The same filters as the list, but not the status.</summary>
		Task<ExpenseSummaryDto> SummaryAsync(int companyId, int userId, ExpenseQuery query, CancellationToken cancellationToken);
		Task<ExpenseExportDto> ExportAsync(int companyId, int userId, ExpenseQuery query, CancellationToken cancellationToken);
		Task<ExpenseResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<ExpenseResult> CreateAsync(int companyId, int userId, ExpenseCreateDto request, CancellationToken cancellationToken);
		Task<ExpenseResult> PatchAsync(int companyId, int userId, int id, ExpensePatchDto request, CancellationToken cancellationToken);
		/// <summary>Approves, or rejects with a reason, an expense that is awaiting approval.</summary>
		Task<ExpenseResult> DecideAsync(int companyId, int userId, int id, bool approve, ExpenseDecisionDto request, CancellationToken cancellationToken);
	}

	/// <summary>The expenses of a company. Nothing is deleted; every change of status, total or assets is kept.</summary>
	public sealed class ExpensesService : IExpensesService
	{
		public ExpensesService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time, ILogger<ExpensesService> logger)
		{
			mAccess = access;
			mRepository = repository;
			mSettings = settings;
			mTime = time;
			mLogger = logger;
		}

		private sealed class Joined
		{
			public required FleetExpense Expense { get; init; }
			public string? CreatedByName { get; init; }
		}

		private IQueryable<FleetExpenseAsset> Links(api_server.OrgAccess.OrgReach reach) => ExpenseReach.SeenLinks(mRepository, mAccess, reach);

		private IQueryable<FleetExpense> Company(api_server.OrgAccess.OrgReach reach) =>
			ExpenseReach.Seen(mRepository, mAccess, reach, mRepository.GetQueryable<FleetExpense>(e => e.CompanyId == reach.CompanyId));

		/// <summary>Every filter except the status.</summary>
		private IQueryable<Joined> Matching(api_server.OrgAccess.OrgReach reach, ExpenseQuery query)
		{
			var rows = from e in Company(reach).AsNoTracking()
				join u in mRepository.GetQueryable<User>().AsNoTracking() on e.CreatedByUserId equals u.Id
				select new Joined { Expense = e, CreatedByName = u.DisplayName };
			if (query.CategoryId is { } category) rows = rows.Where(r => r.Expense.CategoryId == category);
			if (query.From is { } from) rows = rows.Where(r => r.Expense.ExpenseDate >= from);
			if (query.To is { } to) rows = rows.Where(r => r.Expense.ExpenseDate <= to);
			if (query.AssetId is { } asset)
			{
				var links = Links(reach);
				rows = rows.Where(r => links.Any(l => l.ExpenseId == r.Expense.Id && l.CompanyAssetId == asset));
			}
			if (WorkOrderRules.Text(query.Search)?.ToLower() is { } term)
			{
				// The text columns use a nondeterministic collation, which LIKE cannot work with.
				rows = rows.Where(r => ("exp-" + r.Expense.Number.ToString()).Contains(term)
					|| EF.Functions.Collate(r.Expense.Item, "default").ToLower().Contains(term)
					|| (r.Expense.Vendor != null && EF.Functions.Collate(r.Expense.Vendor, "default").ToLower().Contains(term))
					|| (r.Expense.Job != null && EF.Functions.Collate(r.Expense.Job, "default").ToLower().Contains(term))
					|| (r.CreatedByName != null && EF.Functions.Collate(r.CreatedByName, "default").ToLower().Contains(term)));
			}
			return rows;
		}

		private sealed class Valued
		{
			public short CategoryId { get; init; }
			public decimal Value { get; init; }
		}

		private static IQueryable<Joined> InStatus(IQueryable<Joined> rows, short? statusId) =>
			statusId is { } status ? rows.Where(r => r.Expense.StatusId == status) : rows;

		/// <summary>The expenses a summary figure adds up; the list filters by the same condition.</summary>
		private static IQueryable<Joined> Shown(IQueryable<Joined> rows, string? show) => show switch
		{
			"spent" => rows.Where(r => r.Expense.StatusId != ExpenseStatus.Rejected),
			"reimbursable" => rows.Where(r => r.Expense.StatusId == ExpenseStatus.Approved && r.Expense.IsReimbursable),
			_ => rows,
		};

		private IQueryable<Joined> Sort(api_server.OrgAccess.OrgReach reach, IQueryable<Joined> rows, string? sort, bool descending)
		{
			var codes = from l in Links(reach)
				join a in mRepository.GetQueryable<CompanyAsset>().AsNoTracking() on l.CompanyAssetId equals a.Id
				select new { l.ExpenseId, a.AssetCode };
			IOrderedQueryable<Joined>? ordered = sort switch
			{
				"expense" => descending ? rows.OrderByDescending(r => r.Expense.Item) : rows.OrderBy(r => r.Expense.Item),
				"category" => descending ? rows.OrderByDescending(r => r.Expense.CategoryId) : rows.OrderBy(r => r.Expense.CategoryId),
				// By the first code; expenses without an asset come last either way.
				"asset" => descending
					? rows.OrderBy(r => codes.Where(c => c.ExpenseId == r.Expense.Id).Min(c => c.AssetCode) == null)
						.ThenByDescending(r => codes.Where(c => c.ExpenseId == r.Expense.Id).Min(c => c.AssetCode))
					: rows.OrderBy(r => codes.Where(c => c.ExpenseId == r.Expense.Id).Min(c => c.AssetCode) == null)
						.ThenBy(r => codes.Where(c => c.ExpenseId == r.Expense.Id).Min(c => c.AssetCode)),
				"by" => descending ? rows.OrderByDescending(r => r.CreatedByName) : rows.OrderBy(r => r.CreatedByName),
				"total" => descending ? rows.OrderByDescending(r => r.Expense.Total) : rows.OrderBy(r => r.Expense.Total),
				"status" => descending ? rows.OrderByDescending(r => r.Expense.StatusId) : rows.OrderBy(r => r.Expense.StatusId),
				_ => null,
			};
			if (ordered != null) return ordered.ThenByDescending(r => r.Expense.ExpenseDate).ThenByDescending(r => r.Expense.Number);
			// Date: newest first unless the other direction is asked for.
			return sort == "date" && !descending
				? rows.OrderBy(r => r.Expense.ExpenseDate).ThenBy(r => r.Expense.Number)
				: rows.OrderByDescending(r => r.Expense.ExpenseDate).ThenByDescending(r => r.Expense.Number);
		}

		private async Task<List<ExpenseRowDto>> ToRowsAsync(api_server.OrgAccess.OrgReach reach, IQueryable<Joined> rows, int? assetId, CancellationToken cancellationToken)
		{
			var found = await rows.ToListAsync(cancellationToken);
			var ids = found.Select(r => r.Expense.Id).ToList();
			var links = await (from l in Links(reach).Where(l => ids.Contains(l.ExpenseId))
				join a in mRepository.GetQueryable<CompanyAsset>().AsNoTracking() on l.CompanyAssetId equals a.Id
				select new { l.ExpenseId, l.CompanyAssetId, a.AssetCode, l.Share }).ToListAsync(cancellationToken);
			var byExpense = links.ToLookup(l => l.ExpenseId);
			return found.Select(r =>
			{
				var e = r.Expense;
				return new ExpenseRowDto
				{
					Id = e.Id, Number = e.Number, CategoryId = e.CategoryId, ExpenseDate = e.ExpenseDate, Item = e.Item, Vendor = e.Vendor, Job = e.Job, Amount = e.Amount,
					Tip = e.Tip, Tax = e.Tax, Total = e.Total, KindId = e.KindId, IsReimbursable = e.IsReimbursable, StatusId = e.StatusId, Reason = e.Reason,
					CreatedByName = r.CreatedByName, Version = WorkOrderRules.Version(e.LatestUpdate),
					Share = assetId is { } asset ? byExpense[e.Id].Where(l => l.CompanyAssetId == asset).Select(l => (decimal?)l.Share).FirstOrDefault() : null,
					AssetCodes = byExpense[e.Id].Select(l => l.AssetCode ?? "").Order(StringComparer.OrdinalIgnoreCase).ToList(),
				};
			}).ToList();
		}

		public async Task<ExpensePageDto> ListAsync(int companyId, int userId, ExpenseQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var rows = InStatus(Shown(Matching(reach, query), query.Show), query.StatusId);
			var total = await rows.CountAsync(cancellationToken);
			var items = await ToRowsAsync(reach, Sort(reach, rows, query.Sort, query.Descending).Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize),
				query.AssetId, cancellationToken);
			return new ExpensePageDto { Items = items, TotalMatching = total };
		}

		public async Task<ExpenseExportDto> ExportAsync(int companyId, int userId, ExpenseQuery query, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return new() { Items = await ToRowsAsync(reach, Sort(reach, InStatus(Shown(Matching(reach, query), query.Show), query.StatusId), query.Sort, query.Descending), query.AssetId, cancellationToken) };
		}

		public async Task<ExpenseSummaryDto> SummaryAsync(int companyId, int userId, ExpenseQuery query, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var monthStart = new DateOnly(today.Year, today.Month, 1);
			var nextMonth = monthStart.AddMonths(1);
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var company = Company(reach).AsNoTracking();
			var month = await company.Where(e => e.ExpenseDate >= monthStart && e.ExpenseDate < nextMonth && e.StatusId != ExpenseStatus.Rejected)
				.SumAsync(e => e.Total, cancellationToken);
			var awaiting = await company.Where(e => e.StatusId == ExpenseStatus.Awaiting).GroupBy(e => e.StatusId)
				.Select(g => new { Count = g.Count(), Total = g.Sum(e => e.Total) }).SingleOrDefaultAsync(cancellationToken);

			// With an asset filter an expense counts with its share for that asset.
			var matching = Matching(reach, query);
			IQueryable<Valued> Values(IQueryable<Joined> rows) => query.AssetId is { } asset
				? from r in rows
				  join l in Links(reach).Where(l => l.CompanyAssetId == asset) on r.Expense.Id equals l.ExpenseId
				  select new Valued { CategoryId = r.Expense.CategoryId, Value = l.Share }
				: rows.Select(r => new Valued { CategoryId = r.Expense.CategoryId, Value = r.Expense.Total });
			var spent = await Values(Shown(matching, "spent")).GroupBy(v => v.CategoryId)
				.Select(g => new { CategoryId = g.Key, Count = g.Count(), Total = g.Sum(v => v.Value) })
				.ToListAsync(cancellationToken);
			var reimbursable = await Values(Shown(matching, "reimbursable")).SumAsync(v => v.Value, cancellationToken);
			return new ExpenseSummaryDto
			{
				MonthTotal = month,
				AwaitingCount = awaiting?.Count ?? 0,
				AwaitingTotal = awaiting?.Total ?? 0,
				ReimbursableApproved = reimbursable,
				Spend = spent.Sum(g => g.Total),
				SpendCount = spent.Sum(g => g.Count),
				Categories = spent.Select(g => new ExpenseCategorySumDto { CategoryId = g.CategoryId, Total = g.Total })
					.OrderByDescending(c => c.Total).ThenBy(c => c.CategoryId).ToList(),
			};
		}

		public async Task<ExpenseResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var e = await Company(reach).Where(e => e.Id == id).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (e == null) return new(ExpenseOutcome.ExpenseNotFound);

			var assets = await (from l in Links(reach).Where(l => l.ExpenseId == id)
				join a in mRepository.GetQueryable<CompanyAsset>().AsNoTracking() on l.CompanyAssetId equals a.Id
				select new ExpenseAssetDto { AssetId = l.CompanyAssetId, AssetCode = a.AssetCode, Share = l.Share }).ToListAsync(cancellationToken);
			var files = await mRepository.GetQueryable<FleetExpenseFile>(f => f.ExpenseId == id).AsNoTracking().OrderBy(f => f.Id)
				.Select(f => new ExpenseFileDto { Id = f.Id, KindId = f.KindId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes }).ToListAsync(cancellationToken);
			var changes = await mRepository.GetQueryable<FleetExpenseChange>(c => c.ExpenseId == id).AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var userIds = changes.Select(c => c.ChangedByUserId).Append(e.CreatedByUserId).Append(e.DecidedByUserId ?? 0).Distinct().ToList();
			var names = await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			var changedIds = changes.SelectMany(c => c.AddedAssetIds.Concat(c.RemovedAssetIds)).Distinct().ToList();
			var codes = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && changedIds.Contains(a.Id))).AsNoTracking()
				.ToDictionaryAsync(a => a.Id, a => a.AssetCode, cancellationToken);
			List<string> Codes(int[] ids) => ids.Where(i => reach.IsAll || codes.ContainsKey(i)).Select(i => codes.GetValueOrDefault(i) ?? "").Order(StringComparer.OrdinalIgnoreCase).ToList();

			return new(ExpenseOutcome.Done, new ExpenseDto
			{
				Id = e.Id, Number = e.Number, CategoryId = e.CategoryId, ExpenseDate = e.ExpenseDate, Item = e.Item, Vendor = e.Vendor, Job = e.Job, Amount = e.Amount, Tip = e.Tip,
				Tax = e.Tax, Total = e.Total, Miles = e.Miles, MileageRate = e.MileageRate, KindId = e.KindId, IsReimbursable = e.IsReimbursable, Notes = e.Notes,
				StatusId = e.StatusId, CreatedByName = names.GetValueOrDefault(e.CreatedByUserId), CreationDate = e.CreationDate,
				DecidedByName = e.DecidedByUserId is { } decided ? names.GetValueOrDefault(decided) : null, DecidedDate = e.DecidedDate, Reason = e.Reason,
				Assets = assets.OrderBy(a => a.AssetCode, StringComparer.OrdinalIgnoreCase).ToList(), Files = files,
				History = changes.Select(c => new ExpenseChangeDto
				{
					KindId = c.KindId, FromStatusId = c.FromStatusId, ToStatusId = c.ToStatusId, FromTotal = c.FromTotal, ToTotal = c.ToTotal, AddedAssets = Codes(c.AddedAssetIds),
					RemovedAssets = Codes(c.RemovedAssetIds), Reason = c.Reason, UserName = names.GetValueOrDefault(c.ChangedByUserId), ChangedDate = c.ChangedDate,
				}).ToList(),
				Version = WorkOrderRules.Version(e.LatestUpdate),
			});
		}

		public async Task<ExpenseResult> CreateAsync(int companyId, int userId, ExpenseCreateDto request, CancellationToken cancellationToken)
		{
			if (request.ExpenseDate!.Value > await TodayAsync(companyId, cancellationToken)) return FutureDate();
			var assetIds = request.AssetIds?.Distinct().ToList() ?? [];
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (!await AssetsExistAsync(reach, assetIds, cancellationToken)) return new(ExpenseOutcome.AssetNotFound);
			var settings = await SettingsAsync(companyId, cancellationToken);

			var mileage = request.CategoryId == ExpenseCategory.Mileage;
			var amount = mileage ? ExpenseMoney.Mileage(request.Miles!.Value, settings.MileageRate) : request.Amount!.Value;
			var total = amount + (request.Tip ?? 0) + (request.Tax ?? 0);
			if (total <= 0) return NoTotal(mileage);

			var id = 0;
			await InTransactionAsync(async () =>
			{
				var number = await NextNumberAsync(companyId, cancellationToken);
				var expense = new FleetExpense
				{
					CompanyId = companyId,
					Number = number,
					CategoryId = request.CategoryId!.Value,
					ExpenseDate = request.ExpenseDate!.Value,
					Item = request.Item!.Trim(),
					Vendor = WorkOrderRules.Text(request.Vendor),
					Job = WorkOrderRules.Text(request.Job),
					Amount = amount,
					Tip = request.Tip ?? 0,
					Tax = request.Tax ?? 0,
					Total = total,
					Miles = mileage ? request.Miles : null,
					MileageRate = mileage ? settings.MileageRate : null,
					KindId = request.KindId ?? ExpenseKind.WorkRelated,
					IsReimbursable = request.IsReimbursable,
					Notes = WorkOrderRules.Text(request.Notes),
					StatusId = settings.ApprovalRequired ? ExpenseStatus.Awaiting : ExpenseStatus.Approved,
					CreatedByUserId = userId,
					CreationDate = Now(),
				};
				mRepository.Create(expense);
				await mRepository.SaveAsync(cancellationToken);
				foreach (var (asset, share) in ExpenseMoney.Shares(total, assetIds))
				{
					mRepository.Create(new FleetExpenseAsset { ExpenseId = expense.Id, CompanyAssetId = asset, Share = share });
				}
				var created = Change(expense.Id, ExpenseChangeKind.Created, userId);
				created.ToStatusId = expense.StatusId;
				created.ToTotal = total;
				created.AddedAssetIds = assetIds.Order().ToArray();
				mRepository.Create(created);
				await mRepository.SaveAsync(cancellationToken);
				id = expense.Id;
				return new(ExpenseOutcome.Done);
			}, cancellationToken);
			mLogger.LogInformation("Expense {ExpenseId} of company {CompanyId} was logged", id, companyId);
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		public Task<ExpenseResult> PatchAsync(int companyId, int userId, int id, ExpensePatchDto request, CancellationToken cancellationToken) =>
			WriteAsync(companyId, userId, id, () => PatchCoreAsync(companyId, userId, id, request, cancellationToken), cancellationToken);

		public Task<ExpenseResult> DecideAsync(int companyId, int userId, int id, bool approve, ExpenseDecisionDto request, CancellationToken cancellationToken)
		{
			var reason = approve ? null : WorkOrderRules.Text(request.Reason);
			if (!approve && reason == null) return Task.FromResult(new ExpenseResult(ExpenseOutcome.Invalid, Field: "Reason", Message: "Give a reason."));
			return WriteAsync(companyId, userId, id, async () =>
			{
				var e = await TrackedAsync(companyId, userId, id, cancellationToken);
				if (e == null) return new(ExpenseOutcome.ExpenseNotFound);
				if (WorkOrderRules.Version(e.LatestUpdate) != request.Version!.Trim()) return new(ExpenseOutcome.ExpenseChanged);
				if (e.StatusId != ExpenseStatus.Awaiting) return new(ExpenseOutcome.ExpenseNotAwaiting);
				e.StatusId = approve ? ExpenseStatus.Approved : ExpenseStatus.Rejected;
				e.DecidedByUserId = userId;
				e.DecidedDate = Now();
				e.Reason = reason;
				var change = Change(id, ExpenseChangeKind.Status, userId);
				change.FromStatusId = ExpenseStatus.Awaiting;
				change.ToStatusId = e.StatusId;
				change.Reason = reason;
				mRepository.Create(change);
				await mRepository.SaveAsync(cancellationToken);
				return new(ExpenseOutcome.Done);
			}, cancellationToken);
		}

		private async Task<ExpenseResult> WriteAsync(int companyId, int userId, int id, Func<Task<ExpenseResult>> work, CancellationToken cancellationToken)
		{
			ExpenseResult result;
			try
			{
				result = await InTransactionAsync(work, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(ExpenseOutcome.ExpenseChanged);
			}
			return result.Outcome == ExpenseOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		private async Task<FleetExpense?> TrackedAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await Company(reach).Where(x => x.Id == id).AsTracking().SingleOrDefaultAsync(cancellationToken);
		}

		private async Task<ExpenseResult> PatchCoreAsync(int companyId, int userId, int id, ExpensePatchDto r, CancellationToken cancellationToken)
		{
			var e = await TrackedAsync(companyId, userId, id, cancellationToken);
			if (e == null) return new(ExpenseOutcome.ExpenseNotFound);
			if (WorkOrderRules.Version(e.LatestUpdate) != r.Version!.Trim()) return new(ExpenseOutcome.ExpenseChanged);
			var links = await mRepository.GetQueryable<FleetExpenseAsset>(l => l.ExpenseId == id).AsTracking().ToListAsync(cancellationToken);
			var categoryBefore = e.CategoryId;
			var totalBefore = e.Total;
			var reimbursableBefore = e.IsReimbursable;
			var settings = await SettingsAsync(companyId, cancellationToken);

			if (r.ExpenseDate.IsSet && r.ExpenseDate.Value != e.ExpenseDate)
			{
				if (r.ExpenseDate.Value > await TodayAsync(companyId, cancellationToken)) return FutureDate();
				e.ExpenseDate = r.ExpenseDate.Value;
			}
			if (r.CategoryId.IsSet) e.CategoryId = r.CategoryId.Value;
			if (e.CategoryId == ExpenseCategory.Mileage)
			{
				if (r.Amount.IsSet && r.Amount.Value != null) return Field("Amount", "The amount of a mileage expense comes from the miles.");
				var miles = r.Miles.IsSet ? r.Miles.Value : e.Miles;
				if (miles == null) return Field("Miles", "Enter the miles driven.");
				e.Miles = miles;
				// The stored rate stays; only an expense that becomes mileage takes the current one.
				e.MileageRate = categoryBefore == ExpenseCategory.Mileage && e.MileageRate != null ? e.MileageRate : settings.MileageRate;
				e.Amount = ExpenseMoney.Mileage(miles.Value, e.MileageRate.Value);
			}
			else
			{
				if (r.Miles.IsSet && r.Miles.Value != null) return Field("Miles", "Miles are only for mileage.");
				if (r.Amount.IsSet ? r.Amount.Value == null : categoryBefore == ExpenseCategory.Mileage) return Field("Amount", "Enter the purchase amount.");
				if (r.Amount.IsSet) e.Amount = r.Amount.Value!.Value;
				e.Miles = null;
				e.MileageRate = null;
			}
			if (r.Tip.IsSet) e.Tip = r.Tip.Value ?? 0;
			if (r.Tax.IsSet) e.Tax = r.Tax.Value ?? 0;
			e.Total = e.Amount + e.Tip + e.Tax;
			if (e.Total <= 0) return NoTotal(e.CategoryId == ExpenseCategory.Mileage);
			if (r.Item.IsSet) e.Item = r.Item.Value!.Trim();
			if (r.Vendor.IsSet) e.Vendor = WorkOrderRules.Text(r.Vendor.Value);
			if (r.Job.IsSet) e.Job = WorkOrderRules.Text(r.Job.Value);
			if (r.KindId.IsSet) e.KindId = r.KindId.Value;
			if (r.IsReimbursable.IsSet) e.IsReimbursable = r.IsReimbursable.Value;
			if (r.Notes.IsSet) e.Notes = WorkOrderRules.Text(r.Notes.Value);

			var before = links.Select(l => l.CompanyAssetId).ToList();
			var after = r.AssetIds.IsSet ? r.AssetIds.Value?.Distinct().ToList() ?? [] : before;
			// Assets outside the caller's level were not shown to them: they stay.
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (r.AssetIds.IsSet && !reach.IsAll)
			{
				var seen = await Links(reach).Where(l => l.ExpenseId == id).Select(l => l.CompanyAssetId).ToListAsync(cancellationToken);
				after = after.Union(before.Except(seen)).ToList();
			}
			var added = after.Except(before).Order().ToArray();
			var removed = before.Except(after).Order().ToArray();
			// Only new assets are checked: the others were the company's when they were added.
			if (!await AssetsExistAsync(reach, added, cancellationToken)) return new(ExpenseOutcome.AssetNotFound);
			var assetsChanged = added.Length > 0 || removed.Length > 0;
			if (!reach.IsAll && assetsChanged)
			{
				// The area's rule on the assets the save would leave: nothing is written that takes the expense out of the caller's level.
				var left = mRepository.GetQueryable<CompanyAsset>(a => after.Contains(a.Id)).Select(a => new FleetExpenseAsset { ExpenseId = id, CompanyAssetId = a.Id });
				var stored = mRepository.GetQueryable<FleetExpense>(x => x.Id == id && x.CompanyId == companyId);
				if (!await ExpenseReach.Seen(mAccess, reach, stored, left).AnyAsync(cancellationToken)) return Field("AssetIds", "Choose a vehicle or person of your level, or leave this as it is.");
			}
			var totalChanged = e.Total != totalBefore;

			var entry = mRepository.DbContext.Entry(e);
			mRepository.DbContext.ChangeTracker.DetectChanges();
			var rejected = e.StatusId == ExpenseStatus.Rejected;
			// A save that changes nothing writes nothing, except that it submits a rejected expense again.
			if (entry.State == EntityState.Unchanged && !assetsChanged && !rejected) return new(ExpenseOutcome.Done);

			var statusBefore = e.StatusId;
			var matters = totalChanged || e.CategoryId != categoryBefore || assetsChanged || e.IsReimbursable != reimbursableBefore;
			if (rejected) e.StatusId = settings.ApprovalRequired ? ExpenseStatus.Awaiting : ExpenseStatus.Approved;
			else if (e.StatusId == ExpenseStatus.Approved && matters && settings.ApprovalRequired) e.StatusId = ExpenseStatus.Awaiting;
			if (e.StatusId != statusBefore)
			{
				e.DecidedByUserId = null;
				e.DecidedDate = null;
				e.Reason = null;
				var change = Change(id, ExpenseChangeKind.Status, userId);
				change.FromStatusId = statusBefore;
				change.ToStatusId = e.StatusId;
				mRepository.Create(change);
			}
			if (totalChanged)
			{
				var change = Change(id, ExpenseChangeKind.Total, userId);
				change.FromTotal = totalBefore;
				change.ToTotal = e.Total;
				mRepository.Create(change);
			}
			if (assetsChanged)
			{
				var change = Change(id, ExpenseChangeKind.Assets, userId);
				change.AddedAssetIds = added;
				change.RemovedAssetIds = removed;
				mRepository.Create(change);
			}
			if (assetsChanged || totalChanged)
			{
				var shares = ExpenseMoney.Shares(e.Total, after);
				foreach (var link in links)
				{
					if (shares.Remove(link.CompanyAssetId, out var share)) link.Share = share;
					else mRepository.Delete(link);
				}
				foreach (var (asset, share) in shares) mRepository.Create(new FleetExpenseAsset { ExpenseId = id, CompanyAssetId = asset, Share = share });
			}
			// Every change gives the expense a new Version, also one of its assets only, so a second editor cannot overwrite it unseen. EF ignores a mark on
			// LatestUpdate (the database writes it), so an unchanged column is written to make the row's update happen.
			entry.Property(x => x.Total).IsModified = true;
			await mRepository.SaveAsync(cancellationToken);
			return new(ExpenseOutcome.Done);
		}

		private static ExpenseResult Field(string field, string message) => new(ExpenseOutcome.Invalid, Field: field, Message: message);

		private static ExpenseResult FutureDate() => Field("ExpenseDate", "The date cannot be in the future.");

		private static ExpenseResult NoTotal(bool mileage) => Field(mileage ? "Miles" : "Amount", "The total must be above 0.");

		private FleetExpenseChange Change(int expenseId, short kind, int userId) => new()
		{
			ExpenseId = expenseId, KindId = kind, ChangedByUserId = userId, ChangedDate = Now(),
		};

		/// <summary>The counter row stays locked until the transaction ends.</summary>
		private async Task<int> NextNumberAsync(int companyId, CancellationToken cancellationToken) =>
			// ToListAsync, not Single: that would wrap the statement in a subquery, which INSERT ... RETURNING cannot be.
			(await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO fleet_expense_counter ("CompanyId", "LastNumber")
				VALUES ({companyId}, {ExpenseLimits.FirstNumber})
				ON CONFLICT ("CompanyId") DO UPDATE SET "LastNumber" = fleet_expense_counter."LastNumber" + 1
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken)).Single();

		private async Task<ExpenseResult> InTransactionAsync(Func<Task<ExpenseResult>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var result = new ExpenseResult(ExpenseOutcome.Done);
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				result = await work();
				if (result.Outcome == ExpenseOutcome.Done) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return result;
		}

		// Any asset of the company, a sold one included. Another company's asset is answered like a missing one.
		private async Task<bool> AssetsExistAsync(api_server.OrgAccess.OrgReach reach, IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
			ids.Count == 0 || await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == reach.CompanyId && ids.Contains(a.Id))).AsNoTracking()
				.CountAsync(cancellationToken) == ids.Count;

		private async Task<ExpenseSettings> SettingsAsync(int companyId, CancellationToken cancellationToken)
		{
			var all = await mSettings.GetAsync(companyId, cancellationToken);
			string? Value(string name) => all.FirstOrDefault(s => s.Name == name)?.Value;
			return ExpenseSettings.Parse(Value(CompanySettingNames.ExpenseApprovalRequired), Value(CompanySettingNames.ExpenseMileageRate));
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken)
		{
			var zoneId = await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var today = CompanyToday.In(zoneId, mTime.GetUtcNow(), out var known);
			if (!known) mLogger.LogWarning("Time zone {TimeZoneId} of company {CompanyId} is not known on this machine; UTC is used for expenses.", zoneId, companyId);
			return today;
		}

		private DateTime Now() => mTime.GetUtcNow().UtcDateTime;

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly TimeProvider mTime;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
		private readonly ILogger<ExpensesService> mLogger;
	}
}
