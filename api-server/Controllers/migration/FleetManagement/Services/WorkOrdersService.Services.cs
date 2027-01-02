using api_server.Assets;
using api_server.FleetAssets;
using db_model.Assets;
using db_model.FleetManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.FleetManagement
{
	// The service schedules an order covers: generating the order and keeping the schedules in step with its status.
	public sealed partial class WorkOrdersService
	{
		public async Task<WorkOrderResult> CreateFromServicesAsync(int companyId, int userId, WorkOrderFromServicesDto request, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			if (request.AssigneeUserId is { } assignee && !await IsAssignableAsync(reach, assignee, cancellationToken)) return new(WorkOrderOutcome.AssigneeNotMember);
			if (request.ScheduledTime != null && request.ScheduledDate == null) return new(WorkOrderOutcome.TimeWithoutDate);

			var scheduleIds = request.ScheduleIds!.Distinct().ToList();
			var archive = (request.Archive ?? []).Select(a => a!).ToList();
			var id = 0;
			string? detail = null;
			WorkOrderOutcome outcome;
			try
			{
				outcome = await InTransactionAsync(async () =>
				{
					var orderIds = archive.Select(a => a.Id).Distinct().Order().ToArray();
					await LockOrdersAsync(companyId, orderIds, cancellationToken);
					// The schedules of the orders to archive are locked together with the chosen ones, all by id.
					var covered = await mRepository.GetQueryable<FleetWorkOrderService>(l => orderIds.Contains(l.WorkOrderId)).AsNoTracking().Select(l => l.ScheduleId).ToListAsync(cancellationToken);
					await LockSchedulesAsync(companyId, scheduleIds.Concat(covered).Distinct().Order().ToArray(), cancellationToken);

					var schedules = await mAccess.Records(reach, mRepository.GetQueryable<FleetServiceSchedule>(s => s.CompanyId == companyId && scheduleIds.Contains(s.Id)), s => (int?)s.CompanyAssetId).AsNoTracking()
						.OrderBy(s => s.Number).ToListAsync(cancellationToken);
					if (schedules.Count != scheduleIds.Count) return WorkOrderOutcome.ServiceScheduleNotFound;
					var chosen = schedules.Single(s => s.Id == scheduleIds[0]);
					if (schedules.Any(s => s.CompanyAssetId != chosen.CompanyAssetId)) return WorkOrderOutcome.ServicesOfDifferentAssets;
					var refused = await CheckAssetAsync(reach, chosen.CompanyAssetId, cancellationToken);
					if (refused != WorkOrderOutcome.Done) return refused;
					if (schedules.FirstOrDefault(s => !s.IsActive) is { } inactive)
					{
						detail = $"S-{inactive.Number} is not active.";
						return WorkOrderOutcome.ServiceInactive;
					}
					detail = await OtherOpenOrderAsync(scheduleIds, 0, cancellationToken);
					if (detail != null) return WorkOrderOutcome.ServiceAlreadyOrdered;

					var toArchive = await mRepository.GetQueryable<FleetWorkOrder>(o => o.CompanyId == companyId && orderIds.Contains(o.Id)).AsNoTracking()
						.Select(o => new { o.Id, o.CompanyAssetId, o.StatusId, o.LatestUpdate }).ToDictionaryAsync(o => o.Id, cancellationToken);
					foreach (var item in archive)
					{
						if (!toArchive.TryGetValue(item.Id, out var other) || other.CompanyAssetId != chosen.CompanyAssetId) return WorkOrderOutcome.OrderCannotBeArchived;
						if (WorkOrderRules.Version(other.LatestUpdate) != item.Version!.Trim()) return WorkOrderOutcome.WorkOrderChanged;
						if (other.StatusId is not (WorkOrderStatus.Draft or WorkOrderStatus.Approved)) return WorkOrderOutcome.OrderCannotBeArchived;
					}

					request.AssetId = chosen.CompanyAssetId;
					request.CategoryId = chosen.CategoryId;
					request.SourceId = WorkOrderSource.PreventiveMaintenance;
					var order = await InsertAsync(companyId, userId, request, cancellationToken);
					id = order.Id;
					foreach (var scheduleId in scheduleIds) mRepository.Create(new FleetWorkOrderService { WorkOrderId = order.Id, ScheduleId = scheduleId, IsOpen = true });
					await mRepository.SaveAsync(cancellationToken);

					foreach (var item in archive.DistinctBy(a => a.Id).OrderBy(a => a.Id))
					{
						var done = await PatchCoreAsync(companyId, userId, item.Id, new WorkOrderPatchDto { Version = item.Version, ActionId = WorkOrderAction.Archive }, cancellationToken);
						if (done.Outcome != WorkOrderOutcome.Done) return done.Outcome;
					}
					return WorkOrderOutcome.Done;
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
				return new(WorkOrderOutcome.ServiceAlreadyOrdered, Detail: "One of the services is already on an open order.");
			}
			return outcome == WorkOrderOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : new(outcome, Detail: detail);
		}

		/// <summary>Follows a status change with the covered schedules. Returns the refusal text; null when the change is allowed.</summary>
		private async Task<string?> ServicesFollowAsync(int companyId, FleetWorkOrder order, List<FleetWorkOrderService> links, short statusBefore, DateTime? completedBefore,
			CancellationToken cancellationToken)
		{
			var wasOpen = !WorkOrderStatus.IsClosed(statusBefore);
			var isOpen = !WorkOrderStatus.IsClosed(order.StatusId);
			var apply = completedBefore == null && order.CompletedDate != null;
			var undo = completedBefore != null && order.CompletedDate == null;
			if (wasOpen == isOpen && !apply && !undo) return null;

			var ids = links.Select(l => l.ScheduleId).Order().ToArray();
			await LockSchedulesAsync(companyId, ids, cancellationToken);
			if (!wasOpen && isOpen && await OtherOpenOrderAsync(ids, order.Id, cancellationToken) is { } taken) return taken + " Complete or archive that order first.";
			foreach (var link in links) link.IsOpen = isOpen;
			if (!apply && !undo) return null;

			var schedules = await mRepository.GetQueryable<FleetServiceSchedule>(s => s.CompanyId == companyId && ids.Contains(s.Id)).AsTracking()
				.ToDictionaryAsync(s => s.Id, cancellationToken);
			if (undo)
			{
				foreach (var link in links) ServiceCompletion.Undo(schedules[link.ScheduleId], link);
				return null;
			}

			// CompletedDate was set just now, so the completion's day is the company's today.
			var readings = await mFleetAssets.ReadDeviceMetersAsync(companyId, new DeviceMeterScope(AssetId: order.CompanyAssetId), cancellationToken);
			var device = readings.ByAsset.GetValueOrDefault(order.CompanyAssetId);
			var asset = await mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.Id == order.CompanyAssetId).AsNoTracking()
				.Select(a => new { a.ManualOdometerMeters, a.ManualEngineSeconds, a.MeterReadingDate }).SingleAsync(cancellationToken);
			var odometer = order.MeterMeters ?? AssetWarrantyRules.Choose(device?.OdometerMeters, device?.OdometerDate, asset.ManualOdometerMeters, asset.MeterReadingDate).Value;
			var engine = order.MeterEngineSeconds ?? AssetWarrantyRules.Choose(device?.EngineSeconds, device?.EngineDate, asset.ManualEngineSeconds, asset.MeterReadingDate).Value;
			foreach (var link in links) ServiceCompletion.Apply(schedules[link.ScheduleId], link, readings.Today, odometer, engine);
			return null;
		}

		// "S-2 is already on WO-1005." for the first of the schedules that is on an open order other than the given one.
		private async Task<string?> OtherOpenOrderAsync(IReadOnlyCollection<int> scheduleIds, int orderId, CancellationToken cancellationToken)
		{
			var taken = await (from l in mRepository.GetQueryable<FleetWorkOrderService>(l => l.IsOpen && l.WorkOrderId != orderId && scheduleIds.Contains(l.ScheduleId)).AsNoTracking()
				join s in mRepository.GetQueryable<FleetServiceSchedule>().AsNoTracking() on l.ScheduleId equals s.Id
				join o in mRepository.GetQueryable<FleetWorkOrder>().AsNoTracking() on l.WorkOrderId equals o.Id
				orderby s.Number
				select new { Service = s.Number, Order = o.Number }).FirstOrDefaultAsync(cancellationToken);
			return taken == null ? null : $"S-{taken.Service} is already on WO-{taken.Order}.";
		}

		// Row locks until the transaction ends: always orders first, then schedules, each by id.
		private async Task LockOrdersAsync(int companyId, int[] ids, CancellationToken cancellationToken)
		{
			if (ids.Length > 0)
				await mRepository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM fleet_work_order WHERE "Id" = ANY({ids}) AND "CompanyId" = {companyId} ORDER BY "Id" FOR UPDATE
					""").ToListAsync(cancellationToken);
		}

		private async Task LockSchedulesAsync(int companyId, int[] ids, CancellationToken cancellationToken)
		{
			if (ids.Length > 0)
				await mRepository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM fleet_service_schedule WHERE "Id" = ANY({ids}) AND "CompanyId" = {companyId} ORDER BY "Id" FOR UPDATE
					""").ToListAsync(cancellationToken);
		}

		private static bool IsSecondOpenOrder(DbUpdateException e) =>
			e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UX_fleet_work_order_service_open" };
	}
}
