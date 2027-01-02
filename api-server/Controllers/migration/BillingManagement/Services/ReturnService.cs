using api_server.Notifications;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IReturnService
	{
		Task<ReturnResult<OrderReturnsDto>> GetAsync(int companyId, bool forSeller, int orderId, CancellationToken cancellationToken);
		Task<ReturnListDto> ListOpenAsync(int companyId, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> CreateAsync(int companyId, int userId, bool forSeller, int orderId, ReturnCreateDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> WithdrawAsync(int companyId, int userId, bool forSeller, int returnId, ReturnStepDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> TrackingAsync(int companyId, int userId, bool forSeller, int returnId, ReturnTrackingDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> ApproveAsync(int companyId, int userId, int returnId, ReturnApproveDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> RefuseAsync(int companyId, int userId, int returnId, ReturnReasonDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> ReceiveAsync(int companyId, int userId, int returnId, ReturnReceiveDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> ReplaceAsync(int companyId, int userId, int returnId, ReturnTrackingDto request, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> RejectAsync(int companyId, int userId, int returnId, ReturnReasonDto request, CancellationToken cancellationToken);
		Task<ReturnResult<ReturnSettlementDto>> PreviewSettlementAsync(int companyId, int returnId, decimal? fee, CancellationToken cancellationToken);
		Task<ReturnResult<OrderReturnsDto>> SettleAsync(int companyId, int userId, int returnId, ReturnSettleDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Returns of delivered devices. Every change runs in one transaction that locks the order row first and then the return row, checks the return's version and writes its history.
	/// </summary>
	public sealed partial class ReturnService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, IStockMovementService movements, TimeProvider time) : IReturnService
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): numbering a seller's returns.</summary>
		private const int NumberLockClass = 0x52544E53; // "RTNS"

		public async Task<ReturnResult<OrderReturnsDto>> GetAsync(int companyId, bool forSeller, int orderId, CancellationToken cancellationToken)
		{
			var order = await Orders(companyId, forSeller, orderId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (order == null || !await SalesMarks.IsSalesOrderAsync(repository, order.SellerCompanyId, orderId, cancellationToken)) return ReturnResult<OrderReturnsDto>.Fail(ReturnOutcome.OrderNotFound);
			return ReturnResult<OrderReturnsDto>.Ok(await ViewAsync(order, forSeller, cancellationToken));
		}

		public async Task<ReturnListDto> ListOpenAsync(int companyId, CancellationToken cancellationToken)
		{
			var today = await TodayAsync(companyId, cancellationToken);
			var open = repository.GetQueryable<BillingReturn>(r => r.SellerCompanyId == companyId && (r.StatusId == ReturnStatus.Requested || r.StatusId == ReturnStatus.Approved || r.StatusId == ReturnStatus.Received)).OrderBy(r => r.Id);
			return new ReturnListDto { Today = today, Items = companyId == CompanyConsts.PublicCompanyId ? [] : await ReturnReader.ReadAsync(repository, open, true, today, cancellationToken) };
		}

		public async Task<ReturnResult<OrderReturnsDto>> CreateAsync(int companyId, int userId, bool forSeller, int orderId, ReturnCreateDto request, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			var reason = QuoteRules.Normalize(request.Reason) ?? "";
			var exception = QuoteRules.Normalize(request.ExceptionReason);
			var serials = QuoteRules.Normalize(request.Serials);
			if (reason.Length < ReturnRules.ReasonMin || reason.Length > ReturnLimits.Reason) errors["Reason"] = [$"Describe the reason in {ReturnRules.ReasonMin} to {ReturnLimits.Reason} characters."];
			else if (CardNumberRule.HoldsFullCard(reason)) errors["Reason"] = [CardNumberRule.FullCardMessage];
			if (exception != null && !forSeller) errors["ExceptionReason"] = ["Only the supplier can allow a return outside the policy."];
			else if (exception is { Length: > ReturnLimits.Reason }) errors["ExceptionReason"] = [$"At most {ReturnLimits.Reason} characters."];
			else if (CardNumberRule.HoldsFullCard(exception)) errors["ExceptionReason"] = [CardNumberRule.FullCardMessage];
			if (serials is { Length: > ReturnLimits.Serials }) errors["Serials"] = [$"At most {ReturnLimits.Serials} characters."];
			if (!ReturnRules.Kinds.Contains(request.KindId)) errors["KindId"] = ["Pick what is going on."];
			if (errors.Count > 0) return ReturnResult<OrderReturnsDto>.Invalid(errors);

			var done = await StockTransactions.RunAsync<ReturnResult<BillingDocument>>(repository, async () =>
			{
				var order = await LockOrderAsync(companyId, forSeller, orderId, cancellationToken);
				if (order == null) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.OrderNotFound), false);
				var context = await ReturnContext.ReadAsync(repository, order, cancellationToken);
				var delivery = context.Deliveries().FirstOrDefault(d => d.Item.Line.Id == request.LineId && d.ShipmentItemId == request.ShipmentItemId);
				if (delivery == null) return (ReturnResult<BillingDocument>.Invalid("LineId", "Only delivered devices that are not in a return yet can be returned."), false);
				if (request.Quantity < 1 || request.Quantity > delivery.Left) return (ReturnResult<BillingDocument>.Invalid("Quantity", $"Enter 1 to {delivery.Left}."), false);
				var today = await TodayAsync(order.SellerCompanyId, cancellationToken);
				var until = ReturnRules.LastDay(request.KindId, delivery.DeliveredDate);
				var outside = today > until;
				var installed = request.KindId == ReturnKind.Unused && context.IsInstalled;
				if ((outside || installed) && exception == null)
				{
					var why = installed ? ReturnRules.InstalledText : $"{ReturnRules.KindText(request.KindId)} ended on {until:yyyy-MM-dd}.";
					return (ReturnResult<BillingDocument>.Invalid("KindId", forSeller ? $"Outside the policy. {why} Say why you allow it." : why), false);
				}
				var percent = request.KindId == ReturnKind.Unused ? ReturnRules.RestockPercent : 0m;
				var (unitPrice, discount) = context.Price(delivery.Item);
				var now = time.GetUtcNow().UtcDateTime;

				var sellerId = order.SellerCompanyId;
				await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({NumberLockClass}, {sellerId})", cancellationToken);
				var number = (await repository.GetQueryable<BillingReturn>(r => r.SellerCompanyId == sellerId).MaxAsync(r => (int?)r.Number, cancellationToken) ?? ReturnRules.FirstNumber - 1) + 1;
				var row = new BillingReturn
				{
					SellerCompanyId = sellerId, BuyerCompanyId = order.BuyerCompanyId, Number = number, OrderId = order.Id, LineId = delivery.Item.Line.Id, ShipmentItemId = delivery.ShipmentItemId,
					KindId = request.KindId, ResolutionId = ReturnRules.FirstResolution(request.KindId), StatusId = ReturnStatus.Requested, Quantity = request.Quantity, DeliveredDate = delivery.DeliveredDate,
					Serials = serials, Reason = reason, ExceptionReason = outside || installed ? exception : null, RequestedByUserId = userId, RequestedByStaff = forSeller, CreationDate = now,
					FeePercent = percent, FeeAmount = ReturnRules.Fee(ReturnRules.Net(request.Quantity, unitPrice, discount), percent),
				};
				repository.Create(row);
				await repository.SaveAsync(cancellationToken);
				Event(row, userId, now, $"Return of {request.Quantity} × {delivery.Item.Line.Name} asked for: {reason}", outside || installed ? $"Allowed outside the policy: {exception}" : null);
				await repository.SaveAsync(cancellationToken);
				if (!forSeller) await TellAsync(order, false, userId, "return asked", now, cancellationToken);
				return (ReturnResult<BillingDocument>.Ok(order), true);
			}, cancellationToken);
			return await AnswerAsync(done, forSeller, cancellationToken);
		}

		public Task<ReturnResult<OrderReturnsDto>> WithdrawAsync(int companyId, int userId, bool forSeller, int returnId, ReturnStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, forSeller, returnId, request.Version, "withdraw", (row, _, _, now) =>
			{
				row.StatusId = ReturnStatus.Withdrawn;
				row.ClosedAt = now;
				Event(row, userId, now, "Withdrawn", null);
				return null;
			}, cancellationToken);

		public async Task<ReturnResult<OrderReturnsDto>> TrackingAsync(int companyId, int userId, bool forSeller, int returnId, ReturnTrackingDto request, CancellationToken cancellationToken)
		{
			var (carrier, tracking, errors) = Tracking(request);
			if (errors.Count > 0) return ReturnResult<OrderReturnsDto>.Invalid(errors);
			return await StepAsync(companyId, userId, forSeller, returnId, request.Version, "tracking", (row, _, _, now) =>
			{
				row.Carrier = carrier;
				row.TrackingNumber = tracking;
				Event(row, userId, now, $"Sent back, {(carrier == null ? "" : carrier + " ")}tracking {tracking}", null);
				return null;
			}, cancellationToken);
		}

		public async Task<ReturnResult<OrderReturnsDto>> ApproveAsync(int companyId, int userId, int returnId, ReturnApproveDto request, CancellationToken cancellationToken)
		{
			var address = QuoteRules.Normalize(request.SendTo);
			if (address == null || address.Length > ReturnLimits.Address) return ReturnResult<OrderReturnsDto>.Invalid("SendTo", $"Enter the address to send it to, at most {ReturnLimits.Address} characters.");
			if (CardNumberRule.HoldsFullCard(address)) return ReturnResult<OrderReturnsDto>.Invalid("SendTo", CardNumberRule.FullCardMessage);
			return await StepAsync(companyId, userId, true, returnId, request.Version, "approve", (row, context, today, now) =>
			{
				if (row.KindId == ReturnKind.Arrival)
				{
					if (request.ResolutionId is not (ReturnResolution.Money or ReturnResolution.Replacement)) return ReturnResult<BillingDocument>.Invalid("ResolutionId", "Pick a replacement or money back.");
					row.ResolutionId = request.ResolutionId.Value;
				}
				var fee = request.FeePercent;
				if (row.KindId == ReturnKind.Arrival && row.ResolutionId == ReturnResolution.Money)
				{
					var percent = fee ?? 0m;
					if (percent < 0m || percent > 100m) return ReturnResult<BillingDocument>.Invalid("FeePercent", "The restocking fee is 0 to 100%.");
					var item = context.Item(row.LineId)!;
					var (unitPrice, discount) = context.Price(item);
					row.FeePercent = DocumentRules.Round2(percent);
					row.FeeAmount = ReturnRules.Fee(ReturnRules.Net(row.Quantity, unitPrice, discount), row.FeePercent);
				}
				else if (fee != null && fee != row.FeePercent) return ReturnResult<BillingDocument>.Invalid("FeePercent", "The fee of this return was shown to the customer and is not changed here.");
				row.StatusId = ReturnStatus.Approved;
				row.SendTo = address;
				row.SendBy = today.AddDays(ReturnRules.SendDays);
				row.ReplacementFirst = row.ResolutionId == ReturnResolution.Replacement && request.ReplacementFirst;
				row.SellerPaysShipping = row.KindId != ReturnKind.Unused && request.SellerPaysShipping;
				Event(row, userId, now, $"Approved{(row.FeeAmount > 0 ? $" with a {row.FeePercent:0.##}% restocking fee" : "")}{(row.ReplacementFirst ? "; the replacement goes out first" : "")}. Send it by {row.SendBy:yyyy-MM-dd}.", null);
				return null;
			}, cancellationToken);
		}

		public async Task<ReturnResult<OrderReturnsDto>> RefuseAsync(int companyId, int userId, int returnId, ReturnReasonDto request, CancellationToken cancellationToken) =>
			await CloseWithReasonAsync(companyId, userId, returnId, request, "refuse", ReturnStatus.Refused, "Refused", cancellationToken);

		public async Task<ReturnResult<OrderReturnsDto>> RejectAsync(int companyId, int userId, int returnId, ReturnReasonDto request, CancellationToken cancellationToken) =>
			await CloseWithReasonAsync(companyId, userId, returnId, request, "reject", ReturnStatus.NotAccepted, "Not accepted after the check", cancellationToken);

		public async Task<ReturnResult<OrderReturnsDto>> ReceiveAsync(int companyId, int userId, int returnId, ReturnReceiveDto request, CancellationToken cancellationToken)
		{
			var note = QuoteRules.Normalize(request.Note);
			if (note is { Length: > ReturnLimits.Note }) return ReturnResult<OrderReturnsDto>.Invalid("Note", $"At most {ReturnLimits.Note} characters.");
			if (CardNumberRule.HoldsFullCard(note)) return ReturnResult<OrderReturnsDto>.Invalid("Note", CardNumberRule.FullCardMessage);
			if (request.ConditionId is not (ReturnCondition.Unused or ReturnCondition.Faulty or ReturnCondition.Damaged)) return ReturnResult<OrderReturnsDto>.Invalid("ConditionId", "Pick the condition.");
			return await StepAsync(companyId, userId, true, returnId, request.Version, "receive", (row, _, today, now) =>
			{
				var first = row.DeliveredDate;
				if (request.Day is not { } day || day > today || day < first) return ReturnResult<BillingDocument>.Invalid("Day", $"Pick a day from {first:yyyy-MM-dd} to today.");
				row.StatusId = ReturnStatus.Received;
				row.ReceivedDate = day;
				row.ConditionId = request.ConditionId;
				row.ReceiveNote = note;
				var condition = request.ConditionId == ReturnCondition.Unused ? "unused" : request.ConditionId == ReturnCondition.Faulty ? "faulty" : "damaged";
				Event(row, userId, now, $"Received {day:yyyy-MM-dd}, {condition}", note);
				if (row.ReplacementShippedDate != null) Close(row, now);
				return null;
			}, cancellationToken);
		}

		public async Task<ReturnResult<OrderReturnsDto>> ReplaceAsync(int companyId, int userId, int returnId, ReturnTrackingDto request, CancellationToken cancellationToken)
		{
			var (carrier, tracking, errors) = Tracking(request);
			var serials = QuoteRules.Normalize(request.SerialNumbers);
			if (serials is { Length: > ReturnLimits.Serials }) errors["SerialNumbers"] = [$"At most {ReturnLimits.Serials} characters."];
			if (errors.Count > 0) return ReturnResult<OrderReturnsDto>.Invalid(errors);
			return await StepAsync(companyId, userId, true, returnId, request.Version, "replacement", (row, _, today, now) =>
			{
				row.ReplacementShippedDate = today;
				row.ReplacementCarrier = carrier;
				row.ReplacementTracking = tracking;
				row.ReplacementSerials = serials;
				Event(row, userId, now, $"Replacement sent, {(carrier == null ? "" : carrier + " ")}tracking {tracking}", null);
				if (row.StatusId == ReturnStatus.Received) Close(row, now);
				return null;
			}, cancellationToken);
		}

		private Task<ReturnResult<OrderReturnsDto>> CloseWithReasonAsync(int companyId, int userId, int returnId, ReturnReasonDto request, string action, short status, string label, CancellationToken cancellationToken)
		{
			var reason = QuoteRules.Normalize(request.Reason);
			if (reason == null || reason.Length > ReturnLimits.Note) return Task.FromResult(ReturnResult<OrderReturnsDto>.Invalid("Reason", $"Say why, in at most {ReturnLimits.Note} characters."));
			if (CardNumberRule.HoldsFullCard(reason)) return Task.FromResult(ReturnResult<OrderReturnsDto>.Invalid("Reason", CardNumberRule.FullCardMessage));
			return StepAsync(companyId, userId, true, returnId, request.Version, action, (row, _, _, now) =>
			{
				row.StatusId = status;
				row.CloseNote = reason;
				row.ClosedAt = now;
				Event(row, userId, now, $"{label}: {reason}", null);
				return null;
			}, cancellationToken);
		}

		/// <summary>One step of a return: the locks, the version, whether the step is possible now, then the change (null = done).</summary>
		private async Task<ReturnResult<OrderReturnsDto>> StepAsync(int companyId, int userId, bool forSeller, int returnId, long version, string action,
			Func<BillingReturn, ReturnContext, DateOnly, DateTime, ReturnResult<BillingDocument>?> change, CancellationToken cancellationToken)
		{
			var done = await StockTransactions.RunAsync<ReturnResult<BillingDocument>>(repository, async () =>
			{
				var (order, row) = await LockAsync(companyId, forSeller, returnId, cancellationToken);
				if (order == null || row == null) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.ReturnNotFound), false);
				var allowed = forSeller ? ReturnRules.SellerActions(row) : ReturnRules.BuyerActions(row);
				if (version != DocumentRules.VersionOf(row.LatestUpdate) || !allowed.Contains(action)) return (ReturnResult<BillingDocument>.Fail(ReturnOutcome.Changed), false);
				var context = await ReturnContext.ReadAsync(repository, order, cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				if (change(row, context, await TodayAsync(order.SellerCompanyId, cancellationToken), now) is { } failed) return (failed, false);
				await repository.SaveAsync(cancellationToken);
				// The other side is told: the buyer of what the seller decides, the seller of what the customer does.
				string? told = (forSeller, action) switch
				{
					(true, "approve") => "return approved",
					(true, "refuse") => "return refused",
					(true, "reject") => "return not accepted",
					(true, "receive") => "return received",
					(true, "replacement") => "replacement sent",
					(false, "withdraw") => "return withdrawn",
					(false, "tracking") => "return tracking added",
					_ => null,
				};
				if (told != null) await TellAsync(order, forSeller, userId, told, now, cancellationToken);
				return (ReturnResult<BillingDocument>.Ok(order), true);
			}, cancellationToken);
			return await AnswerAsync(done, forSeller, cancellationToken);
		}

		private static (string? Carrier, string Tracking, Dictionary<string, string[]> Errors) Tracking(ReturnTrackingDto request)
		{
			var errors = new Dictionary<string, string[]>();
			var carrier = QuoteRules.Normalize(request.Carrier);
			var tracking = QuoteRules.Normalize(request.TrackingNumber) ?? "";
			if (carrier is { Length: > ReturnLimits.Carrier }) errors["Carrier"] = [$"At most {ReturnLimits.Carrier} characters."];
			if (tracking.Length == 0 || tracking.Length > ReturnLimits.TrackingNumber) errors["TrackingNumber"] = [$"Enter the tracking number, at most {ReturnLimits.TrackingNumber} characters."];
			return (carrier, tracking, errors);
		}

		private async Task TellAsync(BillingDocument order, bool tellBuyer, int userId, string what, DateTime now, CancellationToken cancellationToken)
		{
			var page = tellBuyer ? NoticePage.BuyerOrders : NoticePage.SellerOrders;
			var other = await PageNotices.CompanyAsync(repository, tellBuyer ? order.SellerCompanyId : order.BuyerCompanyId, cancellationToken);
			await PageNotices.TellAsync(repository, page, tellBuyer ? order.BuyerCompanyId : order.SellerCompanyId, userId, $"Order {order.Number}: {what}",
				[tellBuyer ? $"From {other}" : $"Customer {other}"], page.Record("open", tellBuyer ? order.Id : order.SourceQuoteId!.Value), now, cancellationToken);
		}

		private void Close(BillingReturn row, DateTime now)
		{
			row.StatusId = ReturnStatus.Closed;
			row.ClosedAt = now;
		}

		private void Event(BillingReturn row, int userId, DateTime now, string text, string? internalNote) =>
			repository.Create(new BillingReturnEvent
			{
				ReturnId = row.Id, UserId = userId, CreationDate = now, Text = text.Length > ReturnLimits.EventText ? text[..ReturnLimits.EventText] : text, InternalNote = internalNote,
			});

		/// <summary>The order as the seller, or as the buying company that may see it.</summary>
		private IQueryable<BillingDocument> Orders(int companyId, bool forSeller, int orderId)
		{
			var orders = repository.GetQueryable<BillingDocument>(d => d.Id == orderId && d.DocumentTypeId == BillingDocumentType.Order && companyId != CompanyConsts.PublicCompanyId);
			return forSeller ? orders.Where(d => d.SellerCompanyId == companyId) : orders.Where(d => d.BuyerCompanyId == companyId).Where(PurchaseRules.OrderVisible);
		}

		private async Task<BillingDocument?> LockOrderAsync(int companyId, bool forSeller, int orderId, CancellationToken cancellationToken)
		{
			if (!await Orders(companyId, forSeller, orderId).AnyAsync(cancellationToken)) return null;
			var order = (await repository.DbContext.Set<BillingDocument>().FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {orderId} FOR UPDATE").AsNoTracking().ToListAsync(cancellationToken)).SingleOrDefault();
			if (order == null || order.StatusId == BillingDocumentStatus.Cancelled) return null;
			return await SalesMarks.IsSalesOrderAsync(repository, order.SellerCompanyId, orderId, cancellationToken) ? order : null;
		}

		/// <summary>The order row first, then the return row.</summary>
		private async Task<(BillingDocument? Order, BillingReturn? Row)> LockAsync(int companyId, bool forSeller, int returnId, CancellationToken cancellationToken)
		{
			var orderId = await repository.GetQueryable<BillingReturn>(r => r.Id == returnId && (forSeller ? r.SellerCompanyId == companyId : r.BuyerCompanyId == companyId)).AsNoTracking()
				.Select(r => (int?)r.OrderId).FirstOrDefaultAsync(cancellationToken);
			if (orderId == null || await LockOrderAsync(companyId, forSeller, orderId.Value, cancellationToken) is not { } order) return (null, null);
			var row = (await repository.DbContext.Set<BillingReturn>().FromSql($"SELECT * FROM bill_return WHERE \"Id\" = {returnId} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
			return (order, row);
		}

		private async Task<ReturnResult<OrderReturnsDto>> AnswerAsync(ReturnResult<BillingDocument> done, bool forSeller, CancellationToken cancellationToken)
		{
			repository.DbContext.ChangeTracker.Clear();
			return done.Outcome == ReturnOutcome.Done
				? ReturnResult<OrderReturnsDto>.Ok(await ViewAsync(done.Value!, forSeller, cancellationToken))
				: new ReturnResult<OrderReturnsDto>(done.Outcome, null, done.Errors, done.Message);
		}

		private async Task<OrderReturnsDto> ViewAsync(BillingDocument order, bool forSeller, CancellationToken cancellationToken)
		{
			var sellerId = order.SellerCompanyId;
			var today = await TodayAsync(sellerId, cancellationToken);
			var context = await ReturnContext.ReadAsync(repository, order, cancellationToken);
			var returns = await ReturnReader.ReadAsync(repository, repository.GetQueryable<BillingReturn>(r => r.OrderId == order.Id && r.SellerCompanyId == sellerId).OrderByDescending(r => r.Id), forSeller, today, cancellationToken);
			var options = order.StatusId == BillingDocumentStatus.Cancelled ? [] : context.Deliveries().Select(d =>
			{
				var (unitPrice, discount) = context.Price(d.Item);
				return new ReturnOptionDto
				{
					LineId = d.Item.Line.Id, ShipmentItemId = d.ShipmentItemId, Name = d.Item.Line.Name, Sku = d.Item.Line.Sku, DeliveredDate = d.DeliveredDate, Left = d.Left,
					Fees = Enumerable.Range(1, d.Left).Select(n => ReturnRules.Fee(ReturnRules.Net(n, unitPrice, discount), ReturnRules.RestockPercent)).ToList(),
					Kinds = ReturnRules.Kinds.Select(k =>
					{
						var reason = k == ReturnKind.Unused && context.IsInstalled ? ReturnRules.InstalledText : null;
						var until = ReturnRules.LastDay(k, d.DeliveredDate);
						return new ReturnKindDto { KindId = k, Name = ReturnRules.KindText(k), Until = until, Allowed = reason == null && today <= until, Reason = reason };
					}).ToList(),
				};
			}).ToList();
			return new OrderReturnsDto
			{
				Today = today,
				SellerName = await repository.GetQueryable<Company>(c => c.Id == sellerId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) ?? "",
				Policy = new ReturnPolicyDto { UnusedDays = ReturnRules.UnusedDays, RestockPercent = ReturnRules.RestockPercent, ArrivalDays = ReturnRules.ArrivalDays, WarrantyMonths = ReturnRules.WarrantyMonths, SendDays = ReturnRules.SendDays },
				Returns = returns, Options = options, DefaultSendTo = forSeller ? await DefaultSendToAsync(sellerId, cancellationToken) : null,
			};
		}

		/// <summary>The address the seller used last, else the payee and address of Remit-to.</summary>
		private async Task<string?> DefaultSendToAsync(int sellerId, CancellationToken cancellationToken)
		{
			var last = await repository.GetQueryable<BillingReturn>(r => r.SellerCompanyId == sellerId && r.SendTo != null).AsNoTracking().OrderByDescending(r => r.Id).Select(r => r.SendTo).FirstOrDefaultAsync(cancellationToken);
			if (last != null) return last;
			var remit = await RemitToReader.ReadAsync(repository, sellerId, cancellationToken);
			return remit == null ? null : $"{remit.Payee}\n{remit.Address}";
		}

		private async Task<DateOnly> TodayAsync(int companyId, CancellationToken cancellationToken) =>
			CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);
	}
}
