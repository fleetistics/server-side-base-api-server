using db_model.BillingManagement;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public static class ShipmentReader
	{
		/// <summary>
		/// The shipments of an order, oldest first; a line shipped before shipments were recorded reads as one of its own, made from its progress.
		/// The customer gets no cancelled shipments, no source or supplier and no name of the seller's people. The caller has checked who may read the order.
		/// </summary>
		public static async Task<List<ShipmentDto>> ReadAsync(IRepository repository, int orderId, bool forSeller, CancellationToken cancellationToken)
		{
			var lines = await repository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == orderId).AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancellationToken);
			var lineIds = lines.Select(l => l.Id).ToList();
			var byId = lines.ToDictionary(l => l.Id);
			var shipments = await repository.GetQueryable<BillingShipment>(s => s.OrderId == orderId).AsNoTracking().OrderBy(s => s.Number).ToListAsync(cancellationToken);
			var ids = shipments.Select(s => s.Id).ToList();
			var items = await repository.GetQueryable<BillingShipmentItem>(i => ids.Contains(i.ShipmentId)).AsNoTracking().OrderBy(i => i.Id).ToListAsync(cancellationToken);
			var photos = (await repository.GetQueryable<BillingShipmentPhoto>(p => ids.Contains(p.ShipmentId)).AsNoTracking().OrderBy(p => p.Id)
				.Select(p => new { p.Id, p.ShipmentId, p.FileName }).ToListAsync(cancellationToken)).ToLookup(p => p.ShipmentId);
			var userIds = forSeller ? shipments.Select(s => s.CreatedByUserId).Distinct().ToList() : [];
			var names = (await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName }).ToListAsync(cancellationToken))
				.ToDictionary(u => u.Id, u => QuoteRules.PersonName(null, null, u.DisplayName, u.FirstName, u.LastName, u.UserName));

			var result = shipments.Where(s => forSeller || s.CancelledAt == null).Select(s => new ShipmentDto
			{
				Id = s.Id, Number = s.Number, ShippedDate = s.ShippedDate, ShippedByName = forSeller ? names.GetValueOrDefault(s.CreatedByUserId) : null,
				CancelledAt = s.CancelledAt is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null, CancelReason = s.CancelReason,
				Items = items.Where(i => i.ShipmentId == s.Id && byId.ContainsKey(i.LineId)).Select(i => new ShipmentItemDto
				{
					Id = i.Id, LineId = i.LineId, Name = byId[i.LineId].Name, Sku = byId[i.LineId].Sku, Quantity = i.Quantity,
					SourceId = forSeller ? i.SourceId : null, Supplier = forSeller ? i.Supplier : null, SupplierPo = forSeller ? i.SupplierPo : null,
					Carrier = i.Carrier, TrackingNumber = i.TrackingNumber, ExpectedDate = i.ExpectedDate, SerialNumbers = i.SerialNumbers, Imeis = i.Imeis, DeliveredDate = i.DeliveredDate,
				}).ToList(),
				Photos = photos[s.Id].Select(p => new ShipmentPhotoDto { Id = p.Id, Name = p.FileName }).ToList(),
			}).ToList();

			var recorded = items.Where(i => shipments.Any(s => s.Id == i.ShipmentId && s.CancelledAt == null)).Select(i => i.LineId).ToHashSet();
			var earlier = await repository.GetQueryable<BillingOrderLineProgress>(p => lineIds.Contains(p.LineId) && p.ShippedDate != null).AsNoTracking().ToListAsync(cancellationToken);
			result.InsertRange(0, earlier.Where(p => !recorded.Contains(p.LineId)).OrderBy(p => p.ShippedDate).ThenBy(p => byId[p.LineId].Position).Select(p => new ShipmentDto
			{
				Id = 0, Number = 0, ShippedDate = p.ShippedDate!.Value, Photos = [],
				Items = [new ShipmentItemDto { Id = 0, LineId = p.LineId, Name = byId[p.LineId].Name, Sku = byId[p.LineId].Sku, Quantity = byId[p.LineId].Quantity, Carrier = p.Carrier, TrackingNumber = p.TrackingNumber, DeliveredDate = p.DeliveredDate }],
			}));
			return result;
		}
	}
}
