using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>What the returns of one sales order are decided from. Read after the order row is locked when something is to change.</summary>
	public sealed class ReturnContext
	{
		public required BillingDocument Order { get; init; }
		public required List<SalesProgress.Item> Items { get; init; }
		public required List<BillingShipment> Shipments { get; init; }
		public required List<BillingShipmentItem> ShipmentItems { get; init; }
		public required List<BillingReturn> Returns { get; init; }
		/// <summary>The order's one-time invoice that is not void; null when there is none.</summary>
		public required BillingDocument? Invoice { get; init; }
		public required List<BillingDocumentLine> InvoiceLines { get; init; }

		public static async Task<ReturnContext> ReadAsync(IRepository repository, BillingDocument order, CancellationToken cancellationToken)
		{
			var shipments = await repository.GetQueryable<BillingShipment>(s => s.OrderId == order.Id && s.CancelledAt == null).AsNoTracking().ToListAsync(cancellationToken);
			var ids = shipments.Select(s => s.Id).ToList();
			var invoice = await repository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == order.SellerCompanyId && d.SourceOrderId == order.Id && d.DocumentTypeId == BillingDocumentType.Invoice
				&& d.BilledMonth == null && d.StatusId != BillingDocumentStatus.Void).AsNoTracking().OrderByDescending(d => d.Id).FirstOrDefaultAsync(cancellationToken);
			var invoiceId = invoice?.Id ?? 0;
			return new ReturnContext
			{
				Order = order, Items = await SalesProgress.ItemsAsync(repository, order.Id, cancellationToken), Shipments = shipments,
				ShipmentItems = await repository.GetQueryable<BillingShipmentItem>(i => ids.Contains(i.ShipmentId)).AsNoTracking().OrderBy(i => i.Id).ToListAsync(cancellationToken),
				Returns = await repository.GetQueryable<BillingReturn>(r => r.OrderId == order.Id && r.SellerCompanyId == order.SellerCompanyId).AsNoTracking().OrderBy(r => r.Id).ToListAsync(cancellationToken),
				Invoice = invoice,
				InvoiceLines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == invoiceId).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken),
			};
		}

		/// <summary>An installation line of the order is done; devices can then no longer be sent back as unused.</summary>
		public bool IsInstalled => Items.Any(i => i.Line.Sku == SalesRules.InstallationSku && i.Progress?.DoneDate != null);

		public SalesProgress.Item? Item(int lineId) => Items.FirstOrDefault(i => i.Line.Id == lineId);

		/// <summary>The invoice line of an order line: the same product at the same price, as one product may be on two lines; when a draft was edited, the first line of the product.</summary>
		public BillingDocumentLine? InvoiceLine(SalesProgress.Item item) =>
			InvoiceLines.FirstOrDefault(l => l.ProductId == item.Line.ProductId && l.UnitPrice == item.Line.UnitPrice) ?? InvoiceLines.FirstOrDefault(l => l.ProductId == item.Line.ProductId);

		/// <summary>The price the units are billed at and the document's discount: of the invoice line when one bills the product, else of the order line.</summary>
		public (decimal UnitPrice, decimal Discount) Price(SalesProgress.Item item)
		{
			var billed = InvoiceLine(item);
			return billed != null ? (billed.UnitPrice, Invoice!.DiscountPercent ?? 0m) : (item.Line.UnitPrice, Order.DiscountPercent ?? 0m);
		}

		/// <summary>One delivery of a hardware line that still has units to return.</summary>
		public sealed record Delivery(SalesProgress.Item Item, int? ShipmentItemId, DateOnly DeliveredDate, int Left);

		/// <summary>
		/// The delivered hardware that can still be returned. A delivery is a delivered shipment item, or the line itself when it was delivered before shipments were recorded. The units of all
		/// returns that hold any (see <see cref="ReturnRules.HoldsUnits"/>) never exceed what was delivered, per delivery and per line.
		/// </summary>
		public List<Delivery> Deliveries()
		{
			var holding = Returns.Where(ReturnRules.HoldsUnits).ToList();
			var result = new List<Delivery>();
			foreach (var item in Items.Where(i => i.IsHardware))
			{
				var shipped = ShipmentItems.Where(i => i.LineId == item.Line.Id).ToList();
				var delivered = shipped.Count > 0
					? shipped.Where(i => i.DeliveredDate != null).Select(i => (Id: (int?)i.Id, Day: i.DeliveredDate!.Value, Units: (int)Math.Floor(i.Quantity))).ToList()
					: item.Progress?.DeliveredDate is { } day ? [(Id: (int?)null, Day: day, Units: (int)Math.Floor(item.Line.Quantity))] : [];
				var lineLeft = delivered.Sum(d => d.Units) - holding.Where(r => r.LineId == item.Line.Id).Sum(r => r.Quantity);
				foreach (var d in delivered)
				{
					var left = Math.Min(d.Units - holding.Where(r => r.LineId == item.Line.Id && r.ShipmentItemId == d.Id).Sum(r => r.Quantity), lineLeft);
					if (left > 0) result.Add(new Delivery(item, d.Id, d.Day, left));
				}
			}
			return result;
		}
	}
}
