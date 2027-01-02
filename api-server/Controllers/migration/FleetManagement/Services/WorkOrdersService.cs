using api_server.Assets;
using api_server.CompanySettings;
using api_server.FleetAssets;
using api_server.Notifications;
using api_server.OrgStructure;
using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FleetManagement
{
	public enum WorkOrderOutcome
	{
		Done,
		/// <summary>There is no such order in the caller's company.</summary>
		WorkOrderNotFound,
		/// <summary>There is no such asset in the caller's company.</summary>
		AssetNotFound,
		/// <summary>A new or changed asset is Sold.</summary>
		AssetSold,
		/// <summary>A new or changed assignee is not an active member.</summary>
		AssigneeNotMember,
		/// <summary>Schedule without a scheduled date.</summary>
		NoScheduledDate,
		/// <summary>Send to Technician without an assignee.</summary>
		NoAssignee,
		/// <summary>A scheduled time without a scheduled date.</summary>
		TimeWithoutDate,
		/// <summary>Someone else changed the order since it was loaded.</summary>
		WorkOrderChanged,
		/// <summary>There is no such service schedule in the caller's company.</summary>
		ServiceScheduleNotFound,
		/// <summary>The services of one order belong to one asset.</summary>
		ServicesOfDifferentAssets,
		/// <summary>A new order for an inactive service.</summary>
		ServiceInactive,
		/// <summary>A service is already on an open order.</summary>
		ServiceAlreadyOrdered,
		/// <summary>An order to archive is not a Draft or Approved order of the asset.</summary>
		OrderCannotBeArchived,
		/// <summary>Reopening an order whose service is on another open order.</summary>
		ServiceOnOtherOrder,
		/// <summary>The asset of an order that covers services cannot change.</summary>
		WorkOrderHasServices,
		/// <summary>With the new asset the caller would no longer see the order.</summary>
		AssetLosesView,
		/// <summary>With the new assignee the caller would no longer see the order.</summary>
		AssigneeLosesView,
	}

	/// <summary>Detail: the text for the caller when it names a service or an order.</summary>
	public sealed record WorkOrderResult(WorkOrderOutcome Outcome, WorkOrderDto? Value = null, string? Detail = null);

	public sealed record OpenWorkOrder(int Id, int Number, string AssetCode, string Title, short StatusId, short PriorityId, string? AssigneeName, DateOnly? DueDate, DateTime CreationDate, bool IsOutOfService);
	public sealed record WorkOrderQuery(string? Search, short? StatusId, string? Sort, bool Descending, short? PriorityId = null, string? Due = null, int? AssetId = null);

	public interface IWorkOrdersService
	{
		/// <summary>One page of the matching orders.</summary>
		Task<WorkOrderPageDto> ListAsync(int companyId, int userId, WorkOrderQuery query, int page, int pageSize, CancellationToken cancellationToken);

		/// <summary>All matching orders, never cut off.</summary>
		Task<WorkOrderExportDto> ExportAsync(int companyId, int userId, WorkOrderQuery query, CancellationToken cancellationToken);

		/// <summary>The count of every status, not affected by search.</summary>
		Task<WorkOrderSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Every order that is neither completed nor archived, by number.</summary>
		Task<List<OpenWorkOrder>> OpenAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>WorkOrderNotFound on failure.</summary>
		Task<WorkOrderResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);

		/// <summary>Null when the company has no such asset.</summary>
		Task<WorkOrderAssetDto?> AssetAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken);

		Task<WorkOrderResult> CreateAsync(int companyId, int userId, WorkOrderCreateDto request, CancellationToken cancellationToken);

		/// <summary>
		/// As CreateAsync, for a caller that saves something of its own with the order: it runs inside the caller's transaction, which it needs, and commits
		/// nothing. <c>Id</c> is the new order's when the outcome is Done.
		/// </summary>
		Task<(WorkOrderOutcome Outcome, int Id)> CreateInTransactionAsync(int companyId, int userId, WorkOrderCreateDto request, CancellationToken cancellationToken);

		Task<WorkOrderResult> PatchAsync(int companyId, int userId, int id, WorkOrderPatchDto request, CancellationToken cancellationToken);

		/// <summary>One order for the chosen services; the ticked orders are archived with it. All of it happens or nothing.</summary>
		Task<WorkOrderResult> CreateFromServicesAsync(int companyId, int userId, WorkOrderFromServicesDto request, CancellationToken cancellationToken);

		/// <summary>The good rows are saved together as Draft orders; each other row is named with its reason.</summary>
		Task<WorkOrderImportResultDto> ImportAsync(int companyId, int userId, WorkOrderImportDto request, CancellationToken cancellationToken);
	}

	public sealed partial class WorkOrdersService : IWorkOrdersService
	{
		public WorkOrdersService(IRepository repository, IOrgAssignmentsService assignments, IFleetAssetsService fleetAssets, TimeProvider time, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access)
		{
			mAccess = access;
			mRepository = repository;
			mSettings = settings;
			mAssignments = assignments;
			mFleetAssets = fleetAssets;
			mTime = time;
		}

		// An order with what the list shows from other tables.
		private sealed class Joined
		{
			public required FleetWorkOrder Order { get; init; }
			public required string AssetCode { get; init; }
			public string? AssigneeName { get; init; }
		}

		private IQueryable<Joined> Orders(api_server.OrgAccess.OrgReach reach) => Orders(Seen(reach).AsNoTracking());

		private IQueryable<FleetWorkOrder> Seen(api_server.OrgAccess.OrgReach reach) =>
			WorkOrderReach.Seen(mAccess, reach, mRepository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == reach.CompanyId));

		private IQueryable<Joined> Orders(IQueryable<FleetWorkOrder> orders) =>
			from o in orders
			join a in mRepository.GetQueryable<CompanyAsset>().AsNoTracking() on o.CompanyAssetId equals a.Id
			join u in mRepository.GetQueryable<User>().AsNoTracking() on o.AssigneeUserId equals (int?)u.Id into users
			from u in users.DefaultIfEmpty()
			select new Joined { Order = o, AssetCode = a.AssetCode, AssigneeName = u == null ? null : u.DisplayName };

		private async Task<IQueryable<Joined>> MatchingAsync(int companyId, int userId, WorkOrderQuery query, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var orders = Seen(reach).AsNoTracking();
			if (query.Due == WorkOrderRules.DueRisk)
				orders = orders.Where(WorkOrderRules.SlaRisk(CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _)));
			if (query.AssetId is { } asset) orders = orders.Where(o => o.CompanyAssetId == asset);
			var rows = Orders(orders);
			if (query.StatusId is { } status) rows = rows.Where(r => r.Order.StatusId == status);
			if (query.PriorityId is { } priority) rows = rows.Where(r => r.Order.PriorityId == priority);
			if (WorkOrderRules.Text(query.Search)?.ToLowerInvariant() is { } term)
				// The asset code is case-insensitive by collation; a pattern needs the default collation (db-structure §9.7).
				rows = rows.Where(r => ("wo-" + r.Order.Number.ToString()).Contains(term)
					|| EF.Functions.Collate(r.AssetCode, "default").ToLower().Contains(term)
					|| r.Order.Title.ToLower().Contains(term)
					|| (r.AssigneeName != null && EF.Functions.Collate(r.AssigneeName, "default").ToLower().Contains(term)));
			return rows;
		}

		// Empty values are last in both directions; the tie-breaker is the id.
		private static IQueryable<Joined> Sorted(IQueryable<Joined> rows, string? sort, bool descending)
		{
			IOrderedQueryable<Joined> ordered = sort?.ToLowerInvariant() switch
			{
				// Neither completed nor archived first, then the newest.
				"open" => rows.OrderBy(r => r.Order.StatusId == WorkOrderStatus.Completed || r.Order.StatusId == WorkOrderStatus.Archived).ThenByDescending(r => r.Order.Number),
				"asset" => descending ? rows.OrderByDescending(r => r.AssetCode) : rows.OrderBy(r => r.AssetCode),
				"title" => descending ? rows.OrderByDescending(r => r.Order.Title) : rows.OrderBy(r => r.Order.Title),
				"priority" => descending ? rows.OrderByDescending(r => r.Order.PriorityId) : rows.OrderBy(r => r.Order.PriorityId),
				"status" => descending ? rows.OrderByDescending(r => r.Order.StatusId) : rows.OrderBy(r => r.Order.StatusId),
				"assignee" => descending
					? rows.OrderBy(r => r.AssigneeName == null).ThenByDescending(r => r.AssigneeName)
					: rows.OrderBy(r => r.AssigneeName == null).ThenBy(r => r.AssigneeName),
				"due" => descending
					? rows.OrderBy(r => r.Order.DueDate == null).ThenByDescending(r => r.Order.DueDate)
					: rows.OrderBy(r => r.Order.DueDate == null).ThenBy(r => r.Order.DueDate),
				"source" => BySourceName(rows, descending),
				"completed" => descending
					? rows.OrderBy(r => r.Order.CompletedDate == null).ThenByDescending(r => r.Order.CompletedDate)
					: rows.OrderBy(r => r.Order.CompletedDate == null).ThenBy(r => r.Order.CompletedDate),
				_ => null!,
			};
			if (ordered == null) return sort != null && !descending ? rows.OrderBy(r => r.Order.Number) : rows.OrderByDescending(r => r.Order.Number);
			return ordered.ThenBy(r => r.Order.Id);
		}

		// The source sorts by the name the list shows: the rank of each id in that alphabetical order
		// (CSV import, Driver Inspection, DTC / Diagnostic, Operator Complaint, Other, Predictive Alert, Preventive Maintenance, Scheduled Job, Telematics, Walk-around).
		private static IOrderedQueryable<Joined> BySourceName(IQueryable<Joined> rows, bool descending)
		{
			System.Linq.Expressions.Expression<Func<Joined, int>> rank = r =>
				r.Order.SourceId == WorkOrderSource.CsvImport ? 0 :
				r.Order.SourceId == WorkOrderSource.DriverInspection ? 1 :
				r.Order.SourceId == WorkOrderSource.Diagnostic ? 2 :
				r.Order.SourceId == WorkOrderSource.OperatorComplaint ? 3 :
				r.Order.SourceId == WorkOrderSource.Other ? 4 :
				r.Order.SourceId == WorkOrderSource.PredictiveAlert ? 5 :
				r.Order.SourceId == WorkOrderSource.PreventiveMaintenance ? 6 :
				r.Order.SourceId == WorkOrderSource.ScheduledJob ? 7 :
				r.Order.SourceId == WorkOrderSource.Telematics ? 8 : 9;
			var empties = rows.OrderBy(r => r.Order.SourceId == null);
			return descending ? empties.ThenByDescending(rank) : empties.ThenBy(rank);
		}

		// The version is made from LatestUpdate in memory: the query selects the time, the text comes after it.
		private static async Task<List<WorkOrderRowDto>> ToRowsAsync(IQueryable<Joined> rows, CancellationToken cancellationToken) =>
			(await rows.Select(r => new
			{
				r.Order.LatestUpdate,
				Row = new WorkOrderRowDto
				{
				Id = r.Order.Id, Number = r.Order.Number, AssetId = r.Order.CompanyAssetId, AssetCode = r.AssetCode, Title = r.Order.Title,
				PriorityId = r.Order.PriorityId, AssigneeUserId = r.Order.AssigneeUserId, AssigneeName = r.AssigneeName,
				SourceId = r.Order.SourceId, DueDate = r.Order.DueDate, StatusId = r.Order.StatusId, IsOutOfService = r.Order.IsOutOfService, Version = "",
				},
			}).ToListAsync(cancellationToken)).Select(x =>
			{
				x.Row.Version = WorkOrderRules.Version(x.LatestUpdate);
				return x.Row;
			}).ToList();

		public async Task<WorkOrderPageDto> ListAsync(int companyId, int userId, WorkOrderQuery query, int page, int pageSize, CancellationToken cancellationToken)
		{
			var matching = await MatchingAsync(companyId, userId, query, cancellationToken);
			var total = await matching.CountAsync(cancellationToken);
			var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
			var items = await ToRowsAsync(Sorted(matching, query.Sort, query.Descending).Skip(skip).Take(pageSize), cancellationToken);
			int? open = query.AssetId == null ? null
				: await matching.CountAsync(r => r.Order.StatusId != WorkOrderStatus.Completed && r.Order.StatusId != WorkOrderStatus.Archived, cancellationToken);
			return new WorkOrderPageDto { Items = items, TotalMatching = total, OpenMatching = open };
		}

		public async Task<WorkOrderExportDto> ExportAsync(int companyId, int userId, WorkOrderQuery query, CancellationToken cancellationToken) =>
			new() { Items = await ToRowsAsync(Sorted(await MatchingAsync(companyId, userId, query, cancellationToken), query.Sort, query.Descending), cancellationToken) };

		public async Task<List<OpenWorkOrder>> OpenAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			await Orders(await mAccess.ReachAsync(companyId, userId, cancellationToken)).Where(r => r.Order.StatusId != WorkOrderStatus.Completed && r.Order.StatusId != WorkOrderStatus.Archived).OrderBy(r => r.Order.Number)
				.Select(r => new OpenWorkOrder(r.Order.Id, r.Order.Number, r.AssetCode, r.Order.Title, r.Order.StatusId, r.Order.PriorityId, r.AssigneeName, r.Order.DueDate,
					r.Order.CreationDate, r.Order.IsOutOfService))
				.ToListAsync(cancellationToken);

		public async Task<WorkOrderSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var counts = await Seen(reach).AsNoTracking()
				.GroupBy(o => o.StatusId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			return new WorkOrderSummaryDto
			{
				Total = counts.Values.Sum(),
				Statuses = Enumerable.Range(1, WorkOrderStatus.Max).Select(i => new WorkOrderStatusCountDto { StatusId = (short)i, Count = counts.GetValueOrDefault((short)i) }).ToList(),
			};
		}

		public async Task<WorkOrderResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var row = await Orders(reach).Where(r => r.Order.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return new(WorkOrderOutcome.WorkOrderNotFound);
			var photos = await mRepository.GetQueryable<FleetWorkOrderPhoto>(p => p.WorkOrderId == id).AsNoTracking().OrderBy(p => p.Id)
				.Select(p => new WorkOrderPhotoDto { Id = p.Id, Name = p.OriginalName, SizeBytes = p.SizeBytes }).ToListAsync(cancellationToken);
			var services = await (from l in mRepository.GetQueryable<FleetWorkOrderService>(l => l.WorkOrderId == id).AsNoTracking()
				join s in mRepository.GetQueryable<FleetServiceSchedule>().AsNoTracking() on l.ScheduleId equals s.Id
				orderby s.Number
				select new WorkOrderServiceDto { ScheduleId = s.Id, Number = s.Number, Task = s.Task }).ToListAsync(cancellationToken);
			var o = row.Order;
			return new(WorkOrderOutcome.Done, new WorkOrderDto
			{
				Id = o.Id, Number = o.Number, AssetId = o.CompanyAssetId, AssetCode = row.AssetCode, Title = o.Title, StatusId = o.StatusId, PriorityId = o.PriorityId,
				SourceId = o.SourceId, CategoryId = o.CategoryId, RepairTypeId = o.RepairTypeId, ServiceLocationId = o.ServiceLocationId, Vendor = o.Vendor, PoNumber = o.PoNumber,
				DueDate = o.DueDate, ScheduledDate = o.ScheduledDate, ScheduledTime = o.ScheduledTime, AssigneeUserId = o.AssigneeUserId, AssigneeName = row.AssigneeName,
				AssigneeActive = o.AssigneeUserId is { } assignee ? await mAssignments.IsActiveMemberAsync(companyId, assignee, cancellationToken) : null,
				IsOutOfService = o.IsOutOfService, EstimatedHours = o.EstimatedHours, ActualHours = o.ActualHours, EstimatedParts = o.EstimatedParts, EstimatedLabor = o.EstimatedLabor,
				ActualParts = o.ActualParts, ActualLabor = o.ActualLabor, Description = o.Description, SymptomIds = o.SymptomIds.ToList(), DtcCodes = o.DtcCodes,
				CompletionNotes = o.CompletionNotes, MeterMeters = o.MeterMeters, MeterEngineSeconds = o.MeterEngineSeconds, CreationDate = o.CreationDate,
				CompletedDate = o.CompletedDate, Photos = photos, Services = services, Version = WorkOrderRules.Version(o.LatestUpdate),
			});
		}

		public async Task<WorkOrderAssetDto?> AssetAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var asset = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.Id == assetId)).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			if (asset == null) return null;
			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(AssetId: assetId), cancellationToken);
			var device = readings.ByAsset.GetValueOrDefault(assetId);
			var odometer = AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, asset.ManualOdometerMeters, asset.MeterReadingDate);
			var engine = AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, asset.ManualEngineSeconds, asset.MeterReadingDate);

			var own = Orders(reach).Where(r => r.Order.CompanyAssetId == assetId);
			var total = await own.CountAsync(cancellationToken);
			var open = await own.CountAsync(r => r.Order.StatusId != WorkOrderStatus.Completed && r.Order.StatusId != WorkOrderStatus.Archived, cancellationToken);
			var last = await Seen(reach).Where(o => o.CompanyAssetId == assetId && o.CompletedDate != null).AsNoTracking()
				.OrderByDescending(o => o.CompletedDate).ThenByDescending(o => o.Number).Select(o => new { o.CompletedDate, o.Number }).FirstOrDefaultAsync(cancellationToken);
			var orders = await ToRowsAsync(own.OrderBy(r => r.Order.StatusId == WorkOrderStatus.Completed || r.Order.StatusId == WorkOrderStatus.Archived)
				.ThenByDescending(r => r.Order.Number).Take(WorkOrderLimits.AssetOrders), cancellationToken);
			return new WorkOrderAssetDto
			{
				AssetId = asset.Id, AssetCode = asset.AssetCode, Year = asset.Year, Make = asset.Make, Model = asset.Model, Vin = asset.Vin, IsSold = asset.StatusId == AssetStatus.Sold,
				OdometerMeters = odometer.Value, EngineSeconds = engine.Value, OpenCount = open, LastServiceDate = last?.CompletedDate, LastServiceNumber = last?.Number,
				Orders = orders, TotalOrders = total,
			};
		}

		public async Task<WorkOrderResult> CreateAsync(int companyId, int userId, WorkOrderCreateDto request, CancellationToken cancellationToken)
		{
			var refused = await CheckCreateAsync(companyId, userId, request, cancellationToken);
			if (refused != WorkOrderOutcome.Done) return new(refused);

			var id = 0;
			await InTransactionAsync(async () =>
			{
				id = (await InsertAsync(companyId, userId, request, cancellationToken)).Id;
				return WorkOrderOutcome.Done;
			}, cancellationToken);
			return await GetAsync(companyId, userId, id, cancellationToken);
		}

		public async Task<(WorkOrderOutcome Outcome, int Id)> CreateInTransactionAsync(int companyId, int userId, WorkOrderCreateDto request, CancellationToken cancellationToken)
		{
			if (mRepository.DbContext.Database.CurrentTransaction == null) throw new InvalidOperationException("CreateInTransactionAsync must be called inside the caller's transaction.");
			var refused = await CheckCreateAsync(companyId, userId, request, cancellationToken);
			return refused != WorkOrderOutcome.Done ? (refused, 0) : (WorkOrderOutcome.Done, (await InsertAsync(companyId, userId, request, cancellationToken)).Id);
		}

		/// <summary>What a new order must pass before it is saved.</summary>
		private async Task<WorkOrderOutcome> CheckCreateAsync(int companyId, int userId, WorkOrderCreateDto request, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var refused = await CheckAssetAsync(reach, request.AssetId!.Value, cancellationToken);
			if (refused != WorkOrderOutcome.Done) return refused;
			if (request.AssigneeUserId is { } assignee && !await IsAssignableAsync(reach, assignee, cancellationToken)) return WorkOrderOutcome.AssigneeNotMember;
			return request.ScheduledTime != null && request.ScheduledDate == null ? WorkOrderOutcome.TimeWithoutDate : WorkOrderOutcome.Done;
		}

		/// <summary>Saves a checked new order and its history. Runs inside the caller's transaction.</summary>
		private async Task<FleetWorkOrder> InsertAsync(int companyId, int userId, WorkOrderCreateDto request, CancellationToken cancellationToken)
		{
			var order = new FleetWorkOrder
			{
				CompanyId = companyId,
				Number = await NextNumbersAsync(companyId, 1, cancellationToken),
				CompanyAssetId = request.AssetId!.Value,
				CreatedByUserId = userId,
				AssigneeUserId = request.AssigneeUserId,
				Title = request.Title!.Trim(),
				StatusId = request.StatusId ?? WorkOrderStatus.Draft,
				PriorityId = request.PriorityId ?? WorkOrderPriority.Medium,
				SourceId = request.SourceId,
				CategoryId = request.CategoryId,
				RepairTypeId = request.RepairTypeId ?? WorkOrderRepairType.PreventiveMaintenance,
				ServiceLocationId = request.ServiceLocationId ?? WorkOrderServiceLocation.InShop,
				Vendor = WorkOrderRules.Text(request.Vendor),
				PoNumber = WorkOrderRules.Text(request.PoNumber),
				DueDate = request.DueDate,
				ScheduledDate = request.ScheduledDate,
				ScheduledTime = request.ScheduledTime,
				IsOutOfService = request.IsOutOfService ?? false,
				EstimatedHours = request.EstimatedHours,
				EstimatedParts = request.EstimatedParts,
				EstimatedLabor = request.EstimatedLabor,
				Description = WorkOrderRules.Text(request.Description),
				SymptomIds = Symptoms(request.SymptomIds),
				DtcCodes = WorkOrderRules.Text(request.DtcCodes),
				MeterMeters = request.MeterMeters,
				MeterEngineSeconds = request.MeterEngineSeconds,
				CreationDate = Now(),
			};
			Normalize(order);
			mRepository.Create(order);
			await mRepository.SaveAsync(cancellationToken);
			RecordCreated(order, userId);
			await mRepository.SaveAsync(cancellationToken);
			await OrderNotices.CreatedAsync(mRepository, order, userId, Now(), cancellationToken);
			return order;
		}

		public async Task<WorkOrderResult> PatchAsync(int companyId, int userId, int id, WorkOrderPatchDto request, CancellationToken cancellationToken)
		{
			WorkOrderOutcome outcome;
			string? detail = null;
			try
			{
				outcome = await InTransactionAsync(async () =>
				{
					var done = await PatchCoreAsync(companyId, userId, id, request, cancellationToken);
					detail = done.Detail;
					return done.Outcome;
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(WorkOrderOutcome.WorkOrderChanged);
			}
			catch (DbUpdateException e) when (IsSecondOpenOrder(e))
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(WorkOrderOutcome.ServiceOnOtherOrder, Detail: "A service of this order is on another open order.");
			}
			return outcome == WorkOrderOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : new(outcome, Detail: detail);
		}

		/// <summary>Applies a change and saves it. Runs inside the caller's transaction.</summary>
		private async Task<(WorkOrderOutcome Outcome, string? Detail)> PatchCoreAsync(int companyId, int userId, int id, WorkOrderPatchDto request, CancellationToken cancellationToken)
		{
			// Orders are locked before their schedules everywhere, so generating and completing cannot block each other.
			await LockOrdersAsync(companyId, [id], cancellationToken);
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var order = await Seen(reach).Where(o => o.Id == id).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (order == null) return (WorkOrderOutcome.WorkOrderNotFound, null);
			if (WorkOrderRules.Version(order.LatestUpdate) != request.Version!.Trim()) return (WorkOrderOutcome.WorkOrderChanged, null);
			var statusBefore = order.StatusId;
			var completedBefore = order.CompletedDate;
			var told = OrderSnapshot.Of(order);
			var services = await mRepository.GetQueryable<FleetWorkOrderService>(l => l.WorkOrderId == id).AsTracking().ToListAsync(cancellationToken);

			var assetBefore = order.CompanyAssetId;
			var assigneeBefore = order.AssigneeUserId;

			if (request.AssetId.IsSet && request.AssetId.Value != order.CompanyAssetId)
			{
				if (services.Count > 0) return (WorkOrderOutcome.WorkOrderHasServices, null);
				var refused = await CheckAssetAsync(reach, request.AssetId.Value, cancellationToken);
				if (refused != WorkOrderOutcome.Done) return (refused, null);
				order.CompanyAssetId = request.AssetId.Value;
			}
			if (request.AssigneeUserId.IsSet && request.AssigneeUserId.Value != order.AssigneeUserId)
			{
				if (request.AssigneeUserId.Value is { } next && !await IsAssignableAsync(reach, next, cancellationToken)) return (WorkOrderOutcome.AssigneeNotMember, null);
				order.AssigneeUserId = request.AssigneeUserId.Value;
			}
			var assetChanged = order.CompanyAssetId != assetBefore;
			if (!reach.IsAll && (assetChanged || order.AssigneeUserId != assigneeBefore))
			{
				// The area's rule on the values the save would leave: nothing is written that takes the order out of the caller's level.
				var after = mRepository.GetQueryable<FleetWorkOrder>(o => o.Id == id && o.CompanyId == companyId)
					.Select(o => new FleetWorkOrder { CompanyAssetId = order.CompanyAssetId, AssigneeUserId = order.AssigneeUserId, CreatedByUserId = o.CreatedByUserId });
				if (!await WorkOrderReach.Seen(mAccess, reach, after).AnyAsync(cancellationToken)) return (assetChanged ? WorkOrderOutcome.AssetLosesView : WorkOrderOutcome.AssigneeLosesView, null);
			}
			Apply(order, request);

			switch (request.ActionId)
			{
				case WorkOrderAction.Schedule:
					if (order.ScheduledDate == null) return (WorkOrderOutcome.NoScheduledDate, null);
					if (order.StatusId == WorkOrderStatus.Draft) order.StatusId = WorkOrderStatus.Approved;
					break;
				case WorkOrderAction.SendToTechnician:
					if (order.AssigneeUserId == null) return (WorkOrderOutcome.NoAssignee, null);
					order.StatusId = WorkOrderStatus.InProgress;
					break;
				case WorkOrderAction.Complete:
					order.StatusId = WorkOrderStatus.Completed;
					break;
				case WorkOrderAction.Archive:
					order.StatusId = WorkOrderStatus.Archived;
					break;
			}
			if (order.ScheduledTime != null && order.ScheduledDate == null) return (WorkOrderOutcome.TimeWithoutDate, null);
			Normalize(order);
			// Every save moves LatestUpdate (the trigger), so a change of the history alone also gets a new Version.
			mRepository.DbContext.Entry(order).Property(o => o.Title).IsModified = true;
			if (services.Count > 0)
			{
				var refusedService = await ServicesFollowAsync(companyId, order, services, statusBefore, completedBefore, cancellationToken);
				if (refusedService != null) return (WorkOrderOutcome.ServiceOnOtherOrder, refusedService);
			}

			if (order.StatusId != statusBefore) mRepository.Create(Change(order, statusBefore, userId));
			var open = await mRepository.GetQueryable<FleetWorkOrderOutOfService>(p => p.WorkOrderId == id && p.EndDate == null).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (order.IsOutOfService && open == null) mRepository.Create(new FleetWorkOrderOutOfService { WorkOrderId = id, StartDate = Now(), StartedByUserId = userId });
			else if (!order.IsOutOfService && open != null)
			{
				open.EndDate = Now();
				open.EndedByUserId = userId;
			}
			await mRepository.SaveAsync(cancellationToken);
			await OrderNotices.ChangedAsync(mRepository, told, order, userId, Now(), cancellationToken);
			return (WorkOrderOutcome.Done, null);
		}

		private static void Apply(FleetWorkOrder order, WorkOrderPatchDto r)
		{
			if (r.Title.IsSet) order.Title = r.Title.Value!.Trim();
			if (r.StatusId.IsSet) order.StatusId = r.StatusId.Value;
			if (r.PriorityId.IsSet) order.PriorityId = r.PriorityId.Value;
			if (r.SourceId.IsSet) order.SourceId = r.SourceId.Value;
			if (r.CategoryId.IsSet) order.CategoryId = r.CategoryId.Value;
			if (r.RepairTypeId.IsSet) order.RepairTypeId = r.RepairTypeId.Value;
			if (r.ServiceLocationId.IsSet) order.ServiceLocationId = r.ServiceLocationId.Value;
			if (r.Vendor.IsSet) order.Vendor = WorkOrderRules.Text(r.Vendor.Value);
			if (r.PoNumber.IsSet) order.PoNumber = WorkOrderRules.Text(r.PoNumber.Value);
			if (r.DueDate.IsSet) order.DueDate = r.DueDate.Value;
			if (r.ScheduledDate.IsSet) order.ScheduledDate = r.ScheduledDate.Value;
			if (r.ScheduledTime.IsSet) order.ScheduledTime = r.ScheduledTime.Value;
			if (r.IsOutOfService.IsSet) order.IsOutOfService = r.IsOutOfService.Value;
			if (r.EstimatedHours.IsSet) order.EstimatedHours = r.EstimatedHours.Value;
			if (r.ActualHours.IsSet) order.ActualHours = r.ActualHours.Value;
			if (r.EstimatedParts.IsSet) order.EstimatedParts = r.EstimatedParts.Value;
			if (r.EstimatedLabor.IsSet) order.EstimatedLabor = r.EstimatedLabor.Value;
			if (r.ActualParts.IsSet) order.ActualParts = r.ActualParts.Value;
			if (r.ActualLabor.IsSet) order.ActualLabor = r.ActualLabor.Value;
			if (r.Description.IsSet) order.Description = WorkOrderRules.Text(r.Description.Value);
			if (r.SymptomIds.IsSet) order.SymptomIds = Symptoms(r.SymptomIds.Value);
			if (r.DtcCodes.IsSet) order.DtcCodes = WorkOrderRules.Text(r.DtcCodes.Value);
			if (r.CompletionNotes.IsSet) order.CompletionNotes = WorkOrderRules.Text(r.CompletionNotes.Value);
			if (r.MeterMeters.IsSet) order.MeterMeters = r.MeterMeters.Value;
			if (r.MeterEngineSeconds.IsSet) order.MeterEngineSeconds = r.MeterEngineSeconds.Value;
		}

		// The rules that follow from the status and the service location.
		private void Normalize(FleetWorkOrder order)
		{
			if (order.StatusId == WorkOrderStatus.Completed) order.CompletedDate ??= Now();
			else if (order.StatusId != WorkOrderStatus.Archived) order.CompletedDate = null;
			if (WorkOrderStatus.IsClosed(order.StatusId)) order.IsOutOfService = false;
			if (order.ServiceLocationId != WorkOrderServiceLocation.Vendor) order.Vendor = null;
		}

		private void RecordCreated(FleetWorkOrder order, int userId)
		{
			mRepository.Create(Change(order, null, userId));
			if (order.IsOutOfService) mRepository.Create(new FleetWorkOrderOutOfService { WorkOrderId = order.Id, StartDate = Now(), StartedByUserId = userId });
		}

		private FleetWorkOrderStatusChange Change(FleetWorkOrder order, short? from, int userId) => new()
		{
			WorkOrderId = order.Id, FromStatusId = from, ToStatusId = order.StatusId, AssigneeUserId = order.AssigneeUserId, ChangedByUserId = userId, ChangedDate = Now(),
		};

		public async Task<WorkOrderImportResultDto> ImportAsync(int companyId, int userId, WorkOrderImportDto request, CancellationToken cancellationToken)
		{
			var rows = request.Rows!.Select(r => r!).ToList();
			// Looked up in batches, not per row.
			var codes = rows.Select(r => WorkOrderRules.Text(r.Asset)).OfType<string>().Distinct().ToList();
			// Assets and people outside the caller's level are unknown to the file.
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var assetRows = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && codes.Contains(a.AssetCode))).AsNoTracking()
				.Select(a => new { a.Id, a.AssetCode, a.StatusId }).ToListAsync(cancellationToken);
			var assets = assetRows.ToDictionary(a => a.AssetCode, StringComparer.OrdinalIgnoreCase);
			var members = rows.Any(r => WorkOrderRules.Text(r.AssignedTo) != null) ? await ActiveMembersAsync(reach, cancellationToken) : [];
			var byName = members.ToLookup(m => m.Name, m => m.Id, StringComparer.OrdinalIgnoreCase);
			var byEmail = members.Where(m => m.Email != null).ToLookup(m => m.Email!, m => m.Id, StringComparer.OrdinalIgnoreCase);

			var good = new List<FleetWorkOrder>();
			var skipped = new List<WorkOrderImportSkipDto>();
			foreach (var row in rows)
			{
				void Skip(string reason) => skipped.Add(new WorkOrderImportSkipDto { Line = row.Line, Reason = reason });
				var code = WorkOrderRules.Text(row.Asset);
				var title = WorkOrderRules.Text(row.Title);
				var notes = WorkOrderRules.Text(row.Notes);
				if (code == null) { Skip("Asset is empty."); continue; }
				if (title == null) { Skip("Title is empty."); continue; }
				if (title.Length > WorkOrderLimits.Title) { Skip($"Title has more than {WorkOrderLimits.Title} characters."); continue; }
				if (notes?.Length > WorkOrderLimits.Description) { Skip($"Notes have more than {WorkOrderLimits.Description} characters."); continue; }
				if (!assets.TryGetValue(code, out var asset)) { Skip($"There is no asset \"{code}\"."); continue; }
				if (asset.StatusId == AssetStatus.Sold) { Skip($"Asset \"{code}\" is sold."); continue; }
				short priority = WorkOrderPriority.Medium;
				if (WorkOrderRules.Text(row.Priority) is { } priorityText)
				{
					if (WorkOrderRules.PriorityByName(priorityText) is not { } known) { Skip($"Unknown priority \"{priorityText}\"."); continue; }
					priority = known;
				}
				short? category = null;
				if (WorkOrderRules.Text(row.Category) is { } categoryText)
				{
					category = WorkOrderRules.CategoryByName(categoryText);
					if (category == null) { Skip($"Unknown category \"{categoryText}\"."); continue; }
				}
				DateOnly? due = null;
				if (WorkOrderRules.Text(row.DueDate) is { } dueText)
				{
					due = WorkOrderRules.ImportDate(dueText);
					if (due == null) { Skip($"Due date \"{dueText}\" is not a date (use yyyy-MM-dd or M/d/yyyy)."); continue; }
				}
				int? assignee = null;
				if (WorkOrderRules.Text(row.AssignedTo) is { } who)
				{
					var found = byName[who].Concat(byEmail[who]).Distinct().ToList();
					if (found.Count != 1) { Skip(found.Count == 0 ? $"No active member is \"{who}\"." : $"More than one member is \"{who}\"."); continue; }
					assignee = found[0];
				}
				good.Add(new FleetWorkOrder
				{
					CompanyId = companyId, CompanyAssetId = asset.Id, CreatedByUserId = userId, AssigneeUserId = assignee, Title = title, Description = notes,
					StatusId = WorkOrderStatus.Draft, PriorityId = priority, SourceId = WorkOrderSource.CsvImport, CategoryId = category, DueDate = due,
					RepairTypeId = WorkOrderRepairType.PreventiveMaintenance, ServiceLocationId = WorkOrderServiceLocation.InShop, CreationDate = Now(),
				});
			}

			if (good.Count > 0)
				await InTransactionAsync(async () =>
				{
					var number = await NextNumbersAsync(companyId, good.Count, cancellationToken);
					foreach (var order in good)
					{
						order.Id = 0;
						order.Number = number++;
						mRepository.Create(order);
					}
					await mRepository.SaveAsync(cancellationToken);
					foreach (var order in good) RecordCreated(order, userId);
					await mRepository.SaveAsync(cancellationToken);
					await OrderNotices.ImportedAsync(mRepository, companyId, good, userId, Now(), cancellationToken);
					return WorkOrderOutcome.Done;
				}, cancellationToken);
			return new WorkOrderImportResultDto { Added = good.Count, Skipped = skipped };
		}

		private sealed record Member(int Id, string Name, string? Email);

		// The same people IOrgAssignmentsService.IsActiveMemberAsync accepts: an active membership of an active user.
		private async Task<List<Member>> ActiveMembersAsync(api_server.OrgAccess.OrgReach reach, CancellationToken cancellationToken) =>
			(await (from m in mAccess.People(reach, mRepository.GetQueryable<User2Company>(m => m.CompanyId == reach.CompanyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)), m => (int?)m.UserId).AsNoTracking()
					join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on m.UserId equals u.Id
					select new { u.Id, u.DisplayName, u.Email }).ToListAsync(cancellationToken))
			.Select(u => new Member(u.Id, u.DisplayName.Trim(), u.Email?.Trim())).ToList();

		/// <summary>An active member the caller's level has.</summary>
		private async Task<bool> IsAssignableAsync(api_server.OrgAccess.OrgReach reach, int userId, CancellationToken cancellationToken) =>
			await mAssignments.IsActiveMemberAsync(reach.CompanyId, userId, cancellationToken) && await mAccess.SeesPersonAsync(reach, userId, cancellationToken);

		private async Task<WorkOrderOutcome> CheckAssetAsync(api_server.OrgAccess.OrgReach reach, int assetId, CancellationToken cancellationToken)
		{
			var status = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == reach.CompanyId && a.Id == assetId)).AsNoTracking()
				.Select(a => (short?)a.StatusId).SingleOrDefaultAsync(cancellationToken);
			return status == null ? WorkOrderOutcome.AssetNotFound : status == AssetStatus.Sold ? WorkOrderOutcome.AssetSold : WorkOrderOutcome.Done;
		}

		/// <summary>The first of <paramref name="count"/> new numbers. The counter row stays locked until the transaction ends.</summary>
		private async Task<int> NextNumbersAsync(int companyId, int count, CancellationToken cancellationToken)
		{
			var first = WorkOrderLimits.FirstNumber + count - 1;
			// ToListAsync, not Single/First: those would wrap the statement in a subquery, which INSERT ... RETURNING cannot be.
			var last = await mRepository.DbContext.Database.SqlQuery<int>($"""
				INSERT INTO fleet_work_order_counter ("CompanyId", "LastNumber")
				VALUES ({companyId}, {first})
				ON CONFLICT ("CompanyId") DO UPDATE SET "LastNumber" = fleet_work_order_counter."LastNumber" + {count}
				RETURNING "LastNumber" AS "Value"
				""").ToListAsync(cancellationToken);
			return last.Single() - count + 1;
		}

		/// <summary>One transaction inside the execution strategy; committed only when the work reports Done.</summary>
		private async Task<WorkOrderOutcome> InTransactionAsync(Func<Task<WorkOrderOutcome>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var outcome = WorkOrderOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				outcome = await work();
				if (outcome == WorkOrderOutcome.Done) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return outcome;
		}

		private static short[] Symptoms(List<short>? ids) => ids?.Distinct().Order().ToArray() ?? [];

		private DateTime Now() => mTime.GetUtcNow().UtcDateTime;

		private readonly IRepository mRepository;
		private readonly IOrgAssignmentsService mAssignments;
		private readonly IFleetAssetsService mFleetAssets;
		private readonly TimeProvider mTime;
		private readonly ICompanySettingsService mSettings;
		private readonly api_server.OrgAccess.IOrgAccessService mAccess;
	}
}
