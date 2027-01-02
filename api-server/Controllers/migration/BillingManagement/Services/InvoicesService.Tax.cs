using db_model.AccountManagement;
using db_model.BillingManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	/// <summary>The sales tax of invoice drafts under state rules.</summary>
	public sealed partial class InvoicesService
	{
		/// <summary>For a new draft that is already saved, inside its transaction. Nothing while the seller never switched on a state.</summary>
		private async Task TaxNewDraftAsync(BillingDocument doc, CancellationToken cancellationToken, bool quoteSilent = false)
		{
			if (await InvoiceTaxes.ConfigAsync(mRepository, doc.SellerCompanyId, cancellationToken) is not { } config) return;
			var row = InvoiceTaxes.NewRow(quoteSilent);
			await InvoiceTaxes.ApplyAsync(mRepository, config, doc, doc.Lines, row, true, cancellationToken);
			row.DocumentId = doc.Id;
			mRepository.Create(row);
			await mRepository.SaveAsync(cancellationToken);
		}

		/// <summary>The draft of a signed order: an order with tax keeps it as signed.</summary>
		private async Task TaxSignedAsync(BillingDocument doc, BillingDocument order, CancellationToken cancellationToken)
		{
			if (order.TaxAmount == 0m) await TaxNewDraftAsync(doc, cancellationToken, !order.TaxLater);
		}

		/// <summary>A draft made before the company switched on its first state, and not from a quote or order that carries tax.</summary>
		private async Task<bool> CanUseTaxSettingsAsync(BillingDocument doc, CancellationToken cancellationToken)
		{
			if (doc.StatusId != BillingDocumentStatus.Draft) return false;
			var companyId = doc.SellerCompanyId;
			var startedAt = await mRepository.GetQueryable<BillingTaxSettings>(s => s.CompanyId == companyId).AsNoTracking().Select(s => s.StartedAt).FirstOrDefaultAsync(cancellationToken);
			if (startedAt == null || doc.CreationDate >= startedAt) return false;
			if (doc.SourceOrderId is not { } orderId) return true;
			return !await mRepository.GetQueryable<BillingDocument>(o => o.Id == orderId && o.SellerCompanyId == companyId && o.TaxAmount > 0m).AnyAsync(cancellationToken);
		}

		public async Task<InvoiceResult<InvoiceDto>> ChangeSalesTaxAsync(int companyId, int userId, int id, InvoiceTaxActionDto request, CancellationToken cancellationToken)
		{
			var chosen = request.Action == SalesTaxAction.Address ? SalesTaxRules.Find(request.State) : null;
			if (request.Action == SalesTaxAction.Address && chosen == null)
				return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.Invalid, new Dictionary<string, string[]> { ["State"] = ["Choose a state."] });

			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			string? refusal = null;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				refusal = null;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var invoiceType = BillingDocumentType.Invoice;
				var doc = (await db.Set<BillingDocument>().FromSql($"SELECT * FROM bill_document WHERE \"Id\" = {id} AND \"SellerCompanyId\" = {companyId} AND \"DocumentTypeId\" = {invoiceType} FOR UPDATE").ToListAsync(cancellationToken)).SingleOrDefault();
				if (doc == null) { failure = InvoiceOutcome.InvoiceNotFound; return; }
				if (doc.StatusId != BillingDocumentStatus.Draft) { failure = InvoiceOutcome.InvoiceStatusChanged; return; }
				if (request.Version != DocumentRules.VersionOf(doc.LatestUpdate)) { failure = InvoiceOutcome.InvoiceChanged; return; }
				var config = await InvoiceTaxes.ConfigAsync(mRepository, companyId, cancellationToken);
				var row = await InvoiceTaxes.RowAsync(mRepository, id, cancellationToken);
				var isNew = request.Action == SalesTaxAction.Settings;
				// Without a row there is nothing to change: the draft keeps the one rate, or the tax its customer signed.
				if (config == null || (isNew ? row != null || !await CanUseTaxSettingsAsync(doc, cancellationToken) : row == null)) { failure = InvoiceOutcome.InvoiceChanged; return; }
				// A customer signed an order that did not mention sales tax: the draft says so.
				var silent = isNew && doc.SourceOrderId is { } orderId
					&& !await mRepository.GetQueryable<BillingDocument>(o => o.Id == orderId && o.SellerCompanyId == companyId && o.TaxLater).AnyAsync(cancellationToken);
				row ??= InvoiceTaxes.NewRow(silent);

				switch (request.Action)
				{
					case SalesTaxAction.Remove: row.ChoiceId = BillingTaxChoice.Removed; row.IsQuoteSilent = false; break;
					case SalesTaxAction.Apply: row.ChoiceId = BillingTaxChoice.Applied; row.IsQuoteSilent = false; break;
					case SalesTaxAction.Address:
						row.ChosenState = chosen!.Code;
						row.ChosenPlace = InvoiceRules.Normalize(request.Place);
						break;
				}
				var lines = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id).AsNoTracking().ToListAsync(cancellationToken);
				await InvoiceTaxes.ApplyAsync(mRepository, config, doc, lines, row, true, cancellationToken);
				if (request.Action == SalesTaxAction.Apply && row.ReasonId != BillingTaxReason.None)
				{
					failure = InvoiceOutcome.SalesTaxCannotApply;
					refusal = row.ReasonId == BillingTaxReason.StateOff ? $"Sales tax is off for {SalesTaxRules.Find(row.State)!.Name}." : "Choose the state first.";
					return;
				}
				if (isNew)
				{
					row.DocumentId = id;
					mRepository.Create(row);
				}
				// A change of the tax row alone must still move the version of the invoice.
				db.Entry(doc).Property(d => d.Total).IsModified = true;
				var note = request.Action switch
				{
					SalesTaxAction.Remove => "Sales tax removed",
					SalesTaxAction.Apply => "Sales tax applied",
					SalesTaxAction.Address => $"Tax address: {chosen!.Name}{(row.ChosenPlace == null ? "" : row.ChosenPlace == SalesTaxRules.NoPlace ? ", no local tax" : $", {row.ChosenPlace}")}",
					_ => "Sales tax updated from the Sales Tax page",
				};
				mRepository.Create(NewEvent(id, BillingDocumentEventType.SalesTaxChanged, userId, mTime.GetUtcNow().UtcDateTime, amount: doc.TaxAmount, note: note));
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure, message: refusal);
			return InvoiceResult<InvoiceDto>.Ok((await ReadAsync(companyId, id, cancellationToken))!);
		}

		/// <summary>The figures a save of the draft would give, without saving anything.</summary>
		public async Task<InvoiceResult<InvoiceTaxPreviewResultDto>> PreviewSalesTaxAsync(int companyId, int id, InvoiceTaxPreviewDto request, CancellationToken cancellationToken)
		{
			var doc = await Invoices(companyId).Where(d => d.Id == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (doc == null) return InvoiceResult<InvoiceTaxPreviewResultDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			if (doc.StatusId != BillingDocumentStatus.Draft) return InvoiceResult<InvoiceTaxPreviewResultDto>.Fail(InvoiceOutcome.InvoiceStatusChanged);
			var buyerChanged = request.BuyerCompanyId != doc.BuyerCompanyId;
			if (buyerChanged && await FindBuyerAsync(companyId, request.BuyerCompanyId, cancellationToken) == null) return InvoiceResult<InvoiceTaxPreviewResultDto>.Fail(InvoiceOutcome.InvalidBuyer);
			var config = await InvoiceTaxes.ConfigAsync(mRepository, companyId, cancellationToken);
			var row = await mRepository.GetQueryable<BillingInvoiceTax>(t => t.DocumentId == id).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (row == null && buyerChanged && config != null) row = InvoiceTaxes.NewRow();
			if (row == null || config == null) return InvoiceResult<InvoiceTaxPreviewResultDto>.Ok(new InvoiceTaxPreviewResultDto());

			var hadFee = await mRepository.GetQueryable<BillingDocumentLine>(l => l.DocumentId == id && l.ProductId == null && l.Sku == AccountFee.Sku).AnyAsync(cancellationToken);
			var lines = request.Lines.Select(l => new BillingDocumentLine
			{
				ProductId = l.ProductId, Sku = hadFee && InvoiceRules.Normalize(l.Name) == AccountFee.Name ? AccountFee.Sku : "", Quantity = l.Quantity, UnitPrice = l.UnitPrice,
				LineAmount = DocumentRules.LineAmount(l.Quantity, l.UnitPrice), IsRecurring = false,
			}).ToList();
			var totals = DocumentRules.Totals(lines.Select(l => new DocumentRules.MoneyLine(l.LineAmount, false, "")).ToList(), request.DiscountPercent, request.ShippingCost, 0m);
			if (buyerChanged)
			{
				doc.BuyerCompanyId = request.BuyerCompanyId;
				row.ChoiceId = BillingTaxChoice.Automatic;
				row.ChosenState = row.ChosenPlace = null;
				row.IsQuoteSilent = false;
			}
			doc.Subtotal = totals.Subtotal;
			doc.DiscountAmount = totals.DiscountAmount;
			doc.DiscountPercent = request.DiscountPercent;
			doc.ShippingCost = request.ShippingCost;
			await InvoiceTaxes.ApplyAsync(mRepository, config, doc, lines, row, buyerChanged, cancellationToken);
			return InvoiceResult<InvoiceTaxPreviewResultDto>.Ok(new InvoiceTaxPreviewResultDto
			{
				SalesTax = InvoiceTaxes.ToDto(row, true), Subtotal = doc.Subtotal, DiscountAmount = totals.DiscountAmount, TaxAmount = doc.TaxAmount, Total = doc.Total,
			});
		}
	}
}
