using api_server.Inventory;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface ISalesFulfilmentService
	{
		Task<SalesResult<SalesDetailDto>> ShipAsync(int companyId, int userId, int orderId, int lineId, SalesShipDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> DeliverAsync(int companyId, int userId, int orderId, int lineId, SalesDayDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> DoneAsync(int companyId, int userId, int orderId, int lineId, SalesDayDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> EnableBillingAsync(int companyId, int userId, int orderId, int lineId, SalesStepDto request, CancellationToken cancellationToken);
		Task<SalesResult<SalesDetailDto>> CancelAsync(int companyId, int userId, int orderId, SalesReasonDto request, CancellationToken cancellationToken);
	}

	/// <summary>The fulfilment of sales orders. The order row is locked first; every call checks the order's version and answers the whole quote.</summary>
	public sealed class SalesFulfilmentService : ISalesFulfilmentService
	{
		public static readonly string[] Carriers = ["UPS", "FedEx", "USPS", "Other"];

		public SalesFulfilmentService(IRepository repository, ISalesQuotesService quotes, IDiscountRuleService discounts, TimeProvider time)
		{
			mRepository = repository;
			mQuotes = quotes;
			mDiscounts = discounts;
			mTime = time;
		}

		public Task<SalesResult<SalesDetailDto>> ShipAsync(int companyId, int userId, int orderId, int lineId, SalesShipDto request, CancellationToken cancellationToken)
		{
			var carrier = Carriers.FirstOrDefault(c => string.Equals(c, request.Carrier?.Trim(), StringComparison.OrdinalIgnoreCase));
			var tracking = QuoteRules.Normalize(request.TrackingNumber);
			var errors = new Dictionary<string, string[]>();
			if (carrier == null) errors["Carrier"] = ["Choose the carrier."];
			if (tracking == null || tracking.Length > SalesQuoteLimits.TrackingNumber) errors["TrackingNumber"] = [$"Enter a tracking number of at most {SalesQuoteLimits.TrackingNumber} characters."];
			if (errors.Count > 0) return Task.FromResult(SalesResult<SalesDetailDto>.Fail(SalesOutcome.Invalid, errors: errors));
			return StepAsync(companyId, userId, orderId, lineId, request.Version, false, (item, progress, today, order) =>
			{
				if (!item.IsHardware || progress.ShippedDate != null) return SalesOutcome.OrderStatusChanged;
				progress.ShippedDate = today;
				progress.Carrier = carrier;
				progress.TrackingNumber = tracking;
				return SalesOutcome.Done;
			}, cancellationToken);
		}

		public Task<SalesResult<SalesDetailDto>> DeliverAsync(int companyId, int userId, int orderId, int lineId, SalesDayDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, orderId, lineId, request.Version, false, (item, progress, today, order) =>
			{
				if (!item.IsHardware || progress.ShippedDate == null || progress.DeliveredDate != null) return SalesOutcome.OrderStatusChanged;
				if (request.Day is not { } day || day < progress.ShippedDate || day > today) return SalesOutcome.Invalid;
				progress.DeliveredDate = day;
				return SalesOutcome.Done;
			}, cancellationToken);

		public Task<SalesResult<SalesDetailDto>> DoneAsync(int companyId, int userId, int orderId, int lineId, SalesDayDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, orderId, lineId, request.Version, false, (item, progress, today, order) =>
			{
				if (!item.IsService || progress.DoneDate != null) return SalesOutcome.OrderStatusChanged;
				if (request.Day is not { } day || day < order.IssueDate || day > today) return SalesOutcome.Invalid;
				progress.DoneDate = day;
				return SalesOutcome.Done;
			}, cancellationToken);

		public Task<SalesResult<SalesDetailDto>> EnableBillingAsync(int companyId, int userId, int orderId, int lineId, SalesStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, orderId, lineId, request.Version, true, (item, progress, today, order) =>
			{
				if (!item.Line.IsRecurring || progress.BillingEnabledDate != null || progress.BillingStartDate <= today) return SalesOutcome.OrderStatusChanged;
				progress.BillingEnabledDate = today;
				return SalesOutcome.Done;
			}, cancellationToken);

		public async Task<SalesResult<SalesDetailDto>> CancelAsync(int companyId, int userId, int orderId, SalesReasonDto request, CancellationToken cancellationToken)
		{
			var reason = QuoteRules.Normalize(request.Reason);
			if (reason == null || reason.Length > SalesQuoteLimits.CloseReason)
				return SalesResult<SalesDetailDto>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["Reason"] = [$"Enter a reason of at most {SalesQuoteLimits.CloseReason} characters."] });
			return await RunAsync(companyId, async () =>
			{
				var (order, quoteId) = await LockAsync(companyId, orderId, cancellationToken);
				if (order == null) return SalesResult<int>.Fail(SalesOutcome.QuoteNotFound);
				if (request.Version != DocumentRules.VersionOf(order.LatestUpdate)) return SalesResult<int>.Fail(SalesOutcome.Changed);
				if (order.StatusId != BillingDocumentStatus.Open) return SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged);
				var items = await SalesProgress.ItemsAsync(mRepository, orderId, cancellationToken);
				if (items.Any(i => i.Progress?.ShippedDate != null)) return SalesResult<int>.Fail(SalesOutcome.OrderShipped);
				var now = mTime.GetUtcNow().UtcDateTime;
				// Lock order: the order, then its invoice, then its charges. The automatic draft goes with the order; an issued invoice keeps it.
				var draft = await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.SourceOrderId == orderId && d.StatusId == BillingDocumentStatus.Draft).AsNoTracking()
					.Select(d => (int?)d.Id).FirstOrDefaultAsync(cancellationToken);
				if (draft is { } invoiceId)
				{
					var voided = await mRepository.GetQueryable<BillingDocument>(d => d.Id == invoiceId && d.StatusId == BillingDocumentStatus.Draft && d.PaidAmount == 0)
						.ExecuteUpdateAsync(s => s.SetProperty(d => d.StatusId, BillingDocumentStatus.Void).SetProperty(d => d.ClosedAt, (DateTime?)now).SetProperty(d => d.ClosedByUserId, (int?)userId).SetProperty(d => d.CancelReason, "Order cancelled"), cancellationToken);
					if (voided != 1) return SalesResult<int>.Fail(SalesOutcome.OrderInvoiced);
					mRepository.Create(new BillingDocumentEvent { DocumentId = invoiceId, EventTypeId = BillingDocumentEventType.Voided, UserId = userId, CreationDate = now, Note = "Order cancelled" });
				}
				if (await mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.SourceOrderId == orderId && d.StatusId != BillingDocumentStatus.Void).AnyAsync(cancellationToken))
					return SalesResult<int>.Fail(SalesOutcome.OrderInvoiced);
				order.StatusId = BillingDocumentStatus.Cancelled;
				order.ClosedAt = now;
				order.ClosedByUserId = userId;
				order.CancelReason = reason;
				var month = DocumentRules.FirstOfMonth(await mDiscounts.TodayAsync(companyId, cancellationToken));
				// As a stop: nothing is billed from the current month on. A plan already stopped keeps its pause.
				var charges = await mRepository.DbContext.Set<BillingRecurringCharge>().FromSql($"SELECT * FROM bill_recurring_charge WHERE \"OrderId\" = {orderId} ORDER BY \"Id\" FOR UPDATE").ToListAsync(cancellationToken);
				foreach (var charge in charges.Where(c => c.StoppedFrom == null))
				{
					charge.StoppedFrom = month < charge.StartMonth ? charge.StartMonth : month;
					mRepository.Create(new BillingRecurringPause { ChargeId = charge.Id, FromMonth = month });
				}
				await mRepository.GetQueryable<BillingAccountCreditEntry>(e => e.DocumentId == quoteId && e.KindId == CreditEntryKind.SetAside && e.ReleasedAt == null)
					.ExecuteUpdateAsync(s => s.SetProperty(e => e.ReleasedAt, (DateTime?)now), cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				return SalesResult<int>.Ok(quoteId);
			}, cancellationToken);
		}

		/// <summary>One step on one line: the checks, the change, then everything that follows from it. <paramref name="alsoCompleted"/>: the step is allowed on a completed order.</summary>
		private Task<SalesResult<SalesDetailDto>> StepAsync(int companyId, int userId, int orderId, int lineId, long version, bool alsoCompleted,
			Func<SalesProgress.Item, BillingOrderLineProgress, DateOnly, BillingDocument, SalesOutcome> change, CancellationToken cancellationToken) =>
			RunAsync(companyId, async () =>
			{
				var (order, quoteId) = await LockAsync(companyId, orderId, cancellationToken);
				if (order == null) return SalesResult<int>.Fail(SalesOutcome.QuoteNotFound);
				if (version != DocumentRules.VersionOf(order.LatestUpdate)) return SalesResult<int>.Fail(SalesOutcome.Changed);
				if (order.StatusId != BillingDocumentStatus.Open && !(alsoCompleted && order.StatusId == BillingDocumentStatus.Completed)) return SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged);
				var items = await SalesProgress.ItemsAsync(mRepository, orderId, cancellationToken);
				var index = items.FindIndex(i => i.Line.Id == lineId);
				if (index < 0) return SalesResult<int>.Fail(SalesOutcome.LineNotFound);
				var isNew = items[index].Progress == null;
				var progress = items[index].Progress ?? new BillingOrderLineProgress { LineId = lineId };
				var outcome = change(items[index], progress, await mDiscounts.TodayAsync(companyId, cancellationToken), order);
				if (outcome != SalesOutcome.Done)
					return SalesResult<int>.Fail(outcome, errors: outcome == SalesOutcome.Invalid ? new Dictionary<string, string[]> { ["Day"] = ["Pick a day that is not before the step before it and not after today."] } : null);
				progress.UpdatedByUserId = userId;
				if (isNew) mRepository.Create(progress);
				items[index] = items[index] with { Progress = progress };
				mRepository.DbContext.Entry(order).Property(d => d.Total).IsModified = true;
				await SalesProgress.ApplyAsync(mRepository, order, items, userId, mTime.GetUtcNow().UtcDateTime, cancellationToken);
				return SalesResult<int>.Ok(quoteId);
			}, cancellationToken);

		private async Task<SalesResult<SalesDetailDto>> RunAsync(int companyId, Func<Task<SalesResult<int>>> work, CancellationToken cancellationToken)
		{
			SalesResult<int> done;
			try
			{
				done = await StockTransactions.RunAsync<SalesResult<int>>(mRepository, async () =>
				{
					var result = await work();
					return (result, result.Outcome == SalesOutcome.Done);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException) { done = SalesResult<int>.Fail(SalesOutcome.Changed); }
			mRepository.DbContext.ChangeTracker.Clear();
			return done.Outcome == SalesOutcome.Done ? await mQuotes.GetAsync(companyId, done.Value, cancellationToken) : SalesResult<SalesDetailDto>.Fail(done.Outcome, errors: done.Errors);
		}

		/// <summary>The order row, locked, when it is a sales order of this seller; else null.</summary>
		private async Task<(BillingDocument? Order, int QuoteId)> LockAsync(int companyId, int orderId, CancellationToken cancellationToken)
		{
			var orderType = BillingDocumentType.Order;
			var order = (await mRepository.DbContext.Set<BillingDocument>()
				.FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {orderId} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {orderType} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
			if (order?.SourceQuoteId is not { } quoteId || !await mRepository.GetQueryable<BillingSalesQuote>(s => s.DocumentId == quoteId).AnyAsync(cancellationToken)) return (null, 0);
			return (order, quoteId);
		}

		private readonly IRepository mRepository;
		private readonly ISalesQuotesService mQuotes;
		private readonly IDiscountRuleService mDiscounts;
		private readonly TimeProvider mTime;
	}
}
