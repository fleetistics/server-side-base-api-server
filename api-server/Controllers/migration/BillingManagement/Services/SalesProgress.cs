using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>
	/// What follows from the lines of a sales order: when each plan's billing starts, its recurring charge, and whether the order is complete. Run at signing and after every fulfilment step,
	/// inside the caller's transaction with the order row locked. Days before a charge's first full month are not billed here; <c>FirstDaysBilled</c> records that they are open.
	/// </summary>
	public static class SalesProgress
	{
		public sealed record Item(BillingDocumentLine Line, BillingSalesLine Sales, BillingOrderLineProgress? Progress)
		{
			public bool IsHardware => !Line.IsRecurring && Sales.CategoryId == ProductCategory.Hardware;
			public bool IsService => !Line.IsRecurring && Sales.CategoryId == ProductCategory.Service;
		}

		public static async Task<List<Item>> ItemsAsync(IRepository repository, int orderId, CancellationToken cancellationToken)
		{
			var rows = await (from l in repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId).AsNoTracking()
							  join s in repository.GetQueryable<BillingSalesLine>().AsNoTracking() on l.Id equals s.LineId
							  orderby l.Position
							  select new { Line = l, Sales = s }).ToListAsync(cancellationToken);
			var ids = rows.Select(r => r.Line.Id).ToList();
			var progress = await repository.GetQueryable<BillingOrderLineProgress>(p => ids.Contains(p.LineId)).ToDictionaryAsync(p => p.LineId, cancellationToken);
			return rows.Select(r => new Item(r.Line, r.Sales, progress.GetValueOrDefault(r.Line.Id))).ToList();
		}

		/// <summary>Stores what has become known and saves. <paramref name="order"/> is tracked: it becomes Completed when every device is delivered and every service done.</summary>
		public static async Task ApplyAsync(IRepository repository, BillingDocument order, List<Item> items, int userId, DateTime now, CancellationToken cancellationToken)
		{
			var lines = items.Select(i => new SalesRules.OrderLine(i.Line.ProductId ?? 0, i.Line.Sku, i.Line.IsRecurring, i.IsHardware, i.Sales.RequiredProductId, i.Progress?.DeliveredDate, i.Progress?.DoneDate)).ToList();
			// The charges stay locked until the caller commits, so that a run cannot bill one while its start moves.
			var orderId = order.Id;
			var charges = (await repository.DbContext.Set<BillingRecurringCharge>().FromSql($"SELECT * FROM bill_recurring_charge WHERE \"OrderId\" = {orderId} ORDER BY \"Id\" FOR UPDATE").ToListAsync(cancellationToken))
				.ToDictionary(c => c.OrderLineId);
			var chargeIds = charges.Values.Select(c => c.Id).ToList();
			// The charges that are on an invoice: their start no longer moves, or days would be billed twice. A void frees them.
			var onInvoice = chargeIds.Count == 0 ? [] : (await repository.GetQueryable<BillingRecurringChargeMonth>(m => chargeIds.Contains(m.ChargeId)).Select(m => m.ChargeId)
				.Union(repository.GetQueryable<BillingRecurringFirstDays>(d => chargeIds.Contains(d.ChargeId)).Select(d => d.ChargeId)).ToListAsync(cancellationToken)).ToHashSet();
			foreach (var item in items.Where(i => i.Line.IsRecurring))
			{
				var progress = item.Progress;
				var start = SalesRules.BillingStart(lines, item.Line.ProductId ?? 0, item.Sales.StartDays, order.IssueDate, progress?.BillingEnabledDate);
				// A start already set only ever moves to an earlier day.
				if (start is not { } day || progress?.BillingStartDate <= day) continue;
				if (charges.TryGetValue(item.Line.Id, out var billed) && onInvoice.Contains(billed.Id)) continue;
				if (progress == null)
				{
					progress = new BillingOrderLineProgress { LineId = item.Line.Id };
					repository.Create(progress);
				}
				progress.BillingStartDate = day;
				progress.FirstDaysBilled = day.Day == 1;
				progress.UpdatedByUserId = userId;
				var month = SalesRules.FirstFullMonth(day);
				if (charges.TryGetValue(item.Line.Id, out var charge))
				{
					if (month < charge.StartMonth) charge.StartMonth = month;
				}
				else if (item.Line.Quantity - progress.ReturnedUnits is var quantity && quantity > 0)
					// Units of returned devices are not billed.
					repository.Create(new BillingRecurringCharge
					{
						SellerCompanyId = order.SellerCompanyId, BuyerCompanyId = order.BuyerCompanyId, BuyerContactUserId = order.BuyerContactUserId, OrderId = order.Id, OrderLineId = item.Line.Id, ProductId = item.Line.ProductId,
						Sku = item.Line.Sku, Name = item.Line.Name, Quantity = quantity, Unit = item.Line.Unit,
						MonthlyAmount = DocumentRules.MonthlyOf(progress.ReturnedUnits == 0 ? item.Line.LineAmount : DocumentRules.Round2(item.Line.LineAmount * quantity / item.Line.Quantity), item.Line.Unit), StartMonth = month, CreationDate = now,
					});
			}
			if (order.StatusId == BillingDocumentStatus.Open && items.All(i => (!i.IsHardware || i.Progress?.DeliveredDate != null) && (!i.IsService || i.Progress?.DoneDate != null)))
			{
				order.StatusId = BillingDocumentStatus.Completed;
				order.ClosedAt = now;
				order.ClosedByUserId = userId;
			}
			await repository.SaveAsync(cancellationToken);
		}
	}
}
