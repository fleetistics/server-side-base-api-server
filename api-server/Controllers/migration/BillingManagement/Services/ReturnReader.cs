using db_model.BillingManagement;
using db_model.Companies;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>Returns as their readers see them. The customer gets no internal reason or note and no name of the seller's people.</summary>
	public static class ReturnReader
	{
		public static async Task<List<ReturnDto>> ReadAsync(IRepository repository, IQueryable<BillingReturn> query, bool forSeller, DateOnly today, CancellationToken cancellationToken)
		{
			var returns = await query.AsNoTracking().ToListAsync(cancellationToken);
			if (returns.Count == 0) return [];
			var ids = returns.Select(r => r.Id).ToList();
			var lineIds = returns.Select(r => r.LineId).Distinct().ToList();
			var orderIds = returns.Select(r => r.OrderId).Distinct().ToList();
			var buyerIds = returns.Select(r => r.BuyerCompanyId).Distinct().ToList();
			var lines = await repository.GetQueryable<BillingDocumentLine>(l => lineIds.Contains(l.Id)).AsNoTracking().ToDictionaryAsync(l => l.Id, cancellationToken);
			var orders = await repository.GetQueryable<BillingDocument>(d => orderIds.Contains(d.Id)).AsNoTracking().Select(d => new { d.Id, d.Number, d.SourceQuoteId }).ToDictionaryAsync(d => d.Id, cancellationToken);
			var buyers = await repository.GetQueryable<Company>(c => buyerIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			var events = await repository.GetQueryable<BillingReturnEvent>(e => ids.Contains(e.ReturnId)).AsNoTracking().OrderByDescending(e => e.Id).ToListAsync(cancellationToken);
			var names = forSeller ? await PersonNames.ReadAsync(repository, events.Select(e => e.UserId).Distinct().ToList(), cancellationToken) : [];
			var history = events.ToLookup(e => e.ReturnId);
			return returns.Select(r => new ReturnDto
			{
				Id = r.Id, Number = ReturnRules.Number(r.Number), OrderId = r.OrderId, OrderNumber = orders[r.OrderId].Number, QuoteId = orders[r.OrderId].SourceQuoteId, AccountName = buyers.GetValueOrDefault(r.BuyerCompanyId) ?? "",
				LineId = r.LineId, ShipmentItemId = r.ShipmentItemId, Name = lines[r.LineId].Name, Sku = lines[r.LineId].Sku, Quantity = r.Quantity, KindId = r.KindId, ResolutionId = r.ResolutionId, StatusId = r.StatusId,
				State = ReturnRules.State(r, today), IsLate = ReturnRules.IsLate(r, today), Actions = forSeller ? ReturnRules.SellerActions(r) : ReturnRules.BuyerActions(r), Version = DocumentRules.VersionOf(r.LatestUpdate),
				DeliveredDate = r.DeliveredDate, RequestedAt = DateTime.SpecifyKind(r.CreationDate, DateTimeKind.Utc), Serials = r.Serials, Reason = r.Reason, FeePercent = r.FeePercent, FeeAmount = r.FeeAmount,
				FinalFeeAmount = r.FinalFeeAmount, SendTo = r.SendTo, SendBy = r.SendBy, ReplacementFirst = r.ReplacementFirst, SellerPaysShipping = r.SellerPaysShipping, Carrier = r.Carrier, TrackingNumber = r.TrackingNumber,
				ReceivedDate = r.ReceivedDate, ConditionId = r.ConditionId, CloseNote = r.CloseNote, ReplacementShippedDate = r.ReplacementShippedDate, ReplacementCarrier = r.ReplacementCarrier,
				ReplacementTracking = r.ReplacementTracking, ReplacementSerials = r.ReplacementSerials, TakenOffAmount = r.TakenOffAmount, CreditedAmount = r.CreditedAmount, RefundAmount = r.RefundAmount,
				ExceptionReason = forSeller ? r.ExceptionReason : null, FeeReason = forSeller ? r.FeeReason : null, ReceiveNote = forSeller ? r.ReceiveNote : null, PlanNote = forSeller ? r.PlanNote : null,
				History = history[r.Id].Select(e => new ReturnEventDto
				{
					Text = e.Text, At = DateTime.SpecifyKind(e.CreationDate, DateTimeKind.Utc), ByName = forSeller ? names.GetValueOrDefault(e.UserId) : null, InternalNote = forSeller ? e.InternalNote : null,
				}).ToList(),
			}).ToList();
		}
	}
}
