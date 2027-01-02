using api_server.Notifications;
using db_model.BillingManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// The shipments of a sales order. A line's shipped day is set when its whole quantity is shipped and its delivered day when all of it is delivered; only
	/// <see cref="WriteProgress"/> writes those from shipments, inside the transaction that holds the order row.
	/// </summary>
	public sealed partial class SalesFulfilmentService
	{
		private sealed class Step
		{
			public required BillingDocument Order { get; init; }
			public required List<SalesProgress.Item> Items { get; init; }
			public required List<BillingShipment> Shipments { get; init; }
			public required List<BillingShipmentItem> ShipmentItems { get; init; }
			public required DateOnly Today { get; init; }
			public required DateTime Now { get; init; }
			public required int UserId { get; init; }
			public HashSet<int> Touched { get; } = [];
			/// <summary>What the buying company is told about this change; null when nothing.</summary>
			public string? Tell { get; set; }

			/// <summary>The items of a line in shipments that were not cancelled.</summary>
			public List<BillingShipmentItem> Of(int lineId) => ShipmentItems.Where(i => i.LineId == lineId && Shipments.Any(s => s.Id == i.ShipmentId && s.CancelledAt == null)).ToList();

			/// <summary>The units of a line still to ship.</summary>
			public decimal Open(SalesProgress.Item item)
			{
				var rows = Of(item.Line.Id);
				return rows.Count == 0 && item.Progress?.ShippedDate != null ? 0 : item.Line.Quantity - rows.Sum(i => i.Quantity);
			}
		}

		/// <summary>One change of an order's delivery: the checks, the change (null = done), then everything that follows from it.</summary>
		private Task<SalesResult<SalesDetailDto>> OrderStepAsync(int companyId, int userId, int orderId, long version, bool alsoCompleted, Func<Step, Task<SalesResult<int>?>> change, CancellationToken cancellationToken) =>
			RunAsync(companyId, async () =>
			{
				var (order, quoteId) = await LockAsync(companyId, orderId, cancellationToken);
				if (order == null) return SalesResult<int>.Fail(SalesOutcome.QuoteNotFound);
				if (version != DocumentRules.VersionOf(order.LatestUpdate)) return SalesResult<int>.Fail(SalesOutcome.Changed);
				if (order.StatusId != BillingDocumentStatus.Open && !(alsoCompleted && order.StatusId == BillingDocumentStatus.Completed)) return SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged);
				var shipments = await mRepository.GetQueryable<BillingShipment>(s => s.OrderId == orderId).ToListAsync(cancellationToken);
				var ids = shipments.Select(s => s.Id).ToList();
				var step = new Step
				{
					Order = order, Items = await SalesProgress.ItemsAsync(mRepository, orderId, cancellationToken), Shipments = shipments,
					ShipmentItems = await mRepository.GetQueryable<BillingShipmentItem>(i => ids.Contains(i.ShipmentId)).ToListAsync(cancellationToken),
					Today = await mDiscounts.TodayAsync(companyId, cancellationToken), Now = mTime.GetUtcNow().UtcDateTime, UserId = userId,
				};
				if (await change(step) is { } failed) return failed;
				WriteProgress(step);
				mRepository.DbContext.Entry(order).Property(d => d.Total).IsModified = true;
				await SalesProgress.ApplyAsync(mRepository, order, step.Items, userId, step.Now, cancellationToken);
				if (step.Tell != null)
					await PageNotices.TellAsync(mRepository, NoticePage.BuyerOrders, order.BuyerCompanyId, userId, $"Order {order.Number}: {step.Tell}",
						[$"From {await PageNotices.CompanyAsync(mRepository, companyId, cancellationToken)}", PageNotices.Total(order.Total)], NoticePage.BuyerOrders.Record("open", order.Id), step.Now, cancellationToken);
				return SalesResult<int>.Ok(quoteId);
			}, cancellationToken);

		/// <summary>The one writer of what shipments say about their lines.</summary>
		private void WriteProgress(Step step)
		{
			foreach (var lineId in step.Touched)
			{
				var index = step.Items.FindIndex(i => i.Line.Id == lineId);
				var item = step.Items[index];
				var progress = item.Progress;
				if (progress == null)
				{
					progress = new BillingOrderLineProgress { LineId = lineId };
					mRepository.Create(progress);
					step.Items[index] = item with { Progress = progress };
				}
				var rows = step.Of(lineId);
				var number = step.Shipments.ToDictionary(s => s.Id);
				var whole = rows.Count > 0 && rows.Sum(i => i.Quantity) >= item.Line.Quantity;
				var last = whole ? rows.OrderBy(i => number[i.ShipmentId].Number).Last() : null;
				progress.ShippedDate = whole ? rows.Max(i => number[i.ShipmentId].ShippedDate) : null;
				progress.Carrier = last?.Carrier;
				progress.TrackingNumber = last?.TrackingNumber;
				progress.DeliveredDate = whole && rows.All(i => i.DeliveredDate != null) ? rows.Max(i => i.DeliveredDate) : null;
				progress.UpdatedByUserId = step.UserId;
			}
		}

		private static SalesResult<int> Invalid(Dictionary<string, string[]> errors) => SalesResult<int>.Fail(SalesOutcome.Invalid, errors: errors);
		private static SalesResult<int> Invalid(string field, string text) => Invalid(new Dictionary<string, string[]> { [field] = [text] });

		private async Task AddShipmentAsync(Step step, List<BillingShipmentItem> rows, CancellationToken cancellationToken)
		{
			var shipment = new BillingShipment
			{
				OrderId = step.Order.Id, SellerCompanyId = step.Order.SellerCompanyId, Number = step.Shipments.Select(s => s.Number).DefaultIfEmpty().Max() + 1,
				ShippedDate = step.Today, CreatedByUserId = step.UserId, CreationDate = step.Now,
			};
			mRepository.Create(shipment);
			await mRepository.SaveAsync(cancellationToken);
			step.Shipments.Add(shipment);
			step.Tell = "shipment created";
			foreach (var row in rows)
			{
				row.ShipmentId = shipment.Id;
				mRepository.Create(row);
				step.ShipmentItems.Add(row);
				step.Touched.Add(row.LineId);
			}
		}

		/// <summary>The carrier, tracking, expected day and numbers of one item; problems go to <paramref name="errors"/> under <paramref name="key"/>.</summary>
		private static void Fill(BillingShipmentItem row, string? supplier, string? supplierPo, string? carrierName, string? trackingNumber, DateOnly? expected, string? serials, string? imeis, DateOnly shipped,
			string key, Dictionary<string, string[]> errors)
		{
			string? Text(string? value, string field, int max)
			{
				var text = QuoteRules.Normalize(value);
				if (text?.Length > max) errors[key + field] = [$"At most {max} characters."];
				return text;
			}
			string? Numbers(string? value, string field)
			{
				var text = string.Join('\n', (value ?? "").Split('\n').Select(v => v.Trim()).Where(v => v.Length > 0));
				if (text.Length > OrderCareLimits.Serials) errors[key + field] = [$"At most {OrderCareLimits.Serials} characters."];
				return text.Length == 0 ? null : text;
			}
			var drop = row.SourceId == ShipmentSource.DropShip;
			row.Supplier = drop ? Text(supplier, "Supplier", OrderCareLimits.Supplier) : null;
			row.SupplierPo = drop ? Text(supplierPo, "SupplierPo", OrderCareLimits.SupplierPo) : null;
			var carrier = Carriers.FirstOrDefault(c => string.Equals(c, carrierName?.Trim(), StringComparison.OrdinalIgnoreCase));
			var tracking = Text(trackingNumber, "TrackingNumber", SalesQuoteLimits.TrackingNumber);
			if (carrier == null && (!drop || !string.IsNullOrWhiteSpace(carrierName))) errors[key + "Carrier"] = ["Choose the carrier."];
			if (tracking == null && !drop) errors[key + "TrackingNumber"] = ["Enter the tracking number."];
			row.Carrier = carrier;
			row.TrackingNumber = tracking;
			if (expected is { } day && day < shipped) errors[key + "ExpectedDate"] = ["The expected day can't be before the day it shipped."];
			row.ExpectedDate = expected;
			row.SerialNumbers = Numbers(serials, "SerialNumbers");
			row.Imeis = Numbers(imeis, "Imeis");
		}

		public Task<SalesResult<SalesDetailDto>> CreateShipmentAsync(int companyId, int userId, int orderId, ShipmentCreateDto request, CancellationToken cancellationToken) =>
			OrderStepAsync(companyId, userId, orderId, request.Version, false, async step =>
			{
				var asked = request.Items ?? [];
				if (asked.Count == 0) return Invalid("Items", "Pick what this shipment takes.");
				var errors = new Dictionary<string, string[]>();
				var rows = new List<BillingShipmentItem>();
				for (var n = 0; n < asked.Count; n++)
				{
					var from = asked[n];
					var key = $"Items[{n}].";
					var item = step.Items.FirstOrDefault(i => i.Line.Id == from.LineId);
					if (item == null || !item.IsHardware || asked.Take(n).Any(a => a.LineId == from.LineId)) return SalesResult<int>.Fail(SalesOutcome.LineNotFound);
					var open = step.Open(item);
					if (from.Quantity < 1 || from.Quantity != Math.Floor(from.Quantity) || from.Quantity > open) errors[key + "Quantity"] = [open <= 0 ? "All of it is already shipped." : $"Enter a whole number from 1 to {open:0}."];
					if (from.SourceId is not (ShipmentSource.Stock or ShipmentSource.DropShip)) errors[key + "SourceId"] = ["Say where it ships from."];
					var row = new BillingShipmentItem { LineId = from.LineId, Quantity = from.Quantity, SourceId = from.SourceId };
					Fill(row, from.Supplier, from.SupplierPo, from.Carrier, from.TrackingNumber, from.ExpectedDate, from.SerialNumbers, from.Imeis, step.Today, key, errors);
					rows.Add(row);
				}
				if (errors.Count > 0) return Invalid(errors);
				await AddShipmentAsync(step, rows, cancellationToken);
				return null;
			}, cancellationToken);

		public Task<SalesResult<SalesDetailDto>> UpdateShipmentItemAsync(int companyId, int userId, int orderId, int shipmentId, int itemId, ShipmentItemPutDto request, CancellationToken cancellationToken) =>
			OrderStepAsync(companyId, userId, orderId, request.Version, true, step =>
			{
				var shipment = step.Shipments.FirstOrDefault(s => s.Id == shipmentId);
				var row = shipment == null ? null : step.ShipmentItems.FirstOrDefault(i => i.Id == itemId && i.ShipmentId == shipmentId);
				if (row == null) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.ShipmentNotFound));
				if (shipment!.CancelledAt != null) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged));
				var errors = new Dictionary<string, string[]>();
				Fill(row, request.Supplier, request.SupplierPo, request.Carrier, request.TrackingNumber, request.ExpectedDate, request.SerialNumbers, request.Imeis, shipment.ShippedDate, "", errors);
				if (errors.Count > 0) return Task.FromResult<SalesResult<int>?>(Invalid(errors));
				step.Touched.Add(row.LineId);
				return Task.FromResult<SalesResult<int>?>(null);
			}, cancellationToken);

		public Task<SalesResult<SalesDetailDto>> DeliverShipmentItemAsync(int companyId, int userId, int orderId, int shipmentId, int itemId, SalesDayDto request, CancellationToken cancellationToken) =>
			OrderStepAsync(companyId, userId, orderId, request.Version, false, step =>
			{
				var shipment = step.Shipments.FirstOrDefault(s => s.Id == shipmentId);
				var row = shipment == null ? null : step.ShipmentItems.FirstOrDefault(i => i.Id == itemId && i.ShipmentId == shipmentId);
				if (row == null) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.ShipmentNotFound));
				if (shipment!.CancelledAt != null || row.DeliveredDate != null) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged));
				if (request.Day is not { } day || day < shipment.ShippedDate || day > step.Today) return Task.FromResult<SalesResult<int>?>(Invalid("Day", "Pick a day that is not before the step before it and not after today."));
				row.DeliveredDate = day;
				step.Tell = "shipment delivered";
				step.Touched.Add(row.LineId);
				return Task.FromResult<SalesResult<int>?>(null);
			}, cancellationToken);

		public Task<SalesResult<SalesDetailDto>> CancelShipmentAsync(int companyId, int userId, int orderId, int shipmentId, ShipmentCancelDto request, CancellationToken cancellationToken)
		{
			var reason = QuoteRules.Normalize(request.Reason);
			var problem = reason == null ? "Say why the shipment is cancelled." : reason.Length > OrderCareLimits.CancelReason ? $"At most {OrderCareLimits.CancelReason} characters." : CardNumberRule.Holds(reason) ? CardNumberRule.Message : null;
			if (problem != null) return Task.FromResult(SalesResult<SalesDetailDto>.Fail(SalesOutcome.Invalid, errors: new Dictionary<string, string[]> { ["Reason"] = [problem] }));
			return OrderStepAsync(companyId, userId, orderId, request.Version, false, step =>
			{
				var shipment = step.Shipments.FirstOrDefault(s => s.Id == shipmentId);
				if (shipment == null) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.ShipmentNotFound));
				var rows = step.ShipmentItems.Where(i => i.ShipmentId == shipmentId).ToList();
				if (shipment.CancelledAt != null) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.OrderStatusChanged));
				if (rows.Any(i => i.DeliveredDate != null)) return Task.FromResult<SalesResult<int>?>(SalesResult<int>.Fail(SalesOutcome.ShipmentDelivered));
				shipment.CancelledAt = step.Now;
				shipment.CancelledByUserId = userId;
				shipment.CancelReason = reason;
				step.Tell = "shipment was cancelled";
				foreach (var row in rows) step.Touched.Add(row.LineId);
				return Task.FromResult<SalesResult<int>?>(null);
			}, cancellationToken);
		}
	}
}
