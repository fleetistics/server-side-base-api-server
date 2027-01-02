using api_server.CompanySettings;
using api_server.Jobs;
using db_model.BillingManagement;
using db_model.Companies;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public interface IInvoicePaymentsService
	{
		/// <summary>InvoiceNotFound, Invalid, InvoiceStatusChanged or AmountExceedsBalance on failure; a failure saves nothing and burns no number.</summary>
		Task<InvoiceResult<InvoiceDto>> RecordAsync(int companyId, int userId, int invoiceId, PaymentCreateDto request, CancellationToken cancellationToken);

		/// <summary>InvoiceNotFound, PaymentNotFound, PaymentStatusChanged or InvoiceStatusChanged on failure.</summary>
		Task<InvoiceResult<InvoiceDto>> VoidAsync(int companyId, int userId, int invoiceId, int paymentId, InvoiceReasonDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Payments of issued invoices. <c>PaidAmount</c> is a guarded running sum: it changes only here, in the same transaction as the <c>bill_payment</c> row it counts, so it is always
	/// the sum of the valid payments. Record is one guarded UPDATE of the invoice (it waits on the row lock, re-checks the committed balance and matches nothing when it would overpay);
	/// void is a guarded UPDATE of the payment, then of the invoice. Lock order: invoice row then the PAY counter row; payment row then invoice row. Nothing runs outside a request.
	/// </summary>
	public sealed class InvoicePaymentsService : IInvoicePaymentsService
	{
		public InvoicePaymentsService(IRepository repository, ICompanySettingsService settings, IDocumentNumberService numbers, IInvoicesService invoices, TimeProvider time)
		{
			mRepository = repository;
			mSettings = settings;
			mNumbers = numbers;
			mInvoices = invoices;
			mTime = time;
		}

		public async Task<InvoiceResult<InvoiceDto>> RecordAsync(int companyId, int userId, int invoiceId, PaymentCreateDto request, CancellationToken cancellationToken)
		{
			var today = CompanyToday.In(await mSettings.GetTimeZoneIdAsync(companyId, cancellationToken), mTime.GetUtcNow(), out _);
			var doc = await Invoices(companyId).Where(d => d.Id == invoiceId).AsNoTracking().Select(d => new { d.StatusId, d.BuyerCompanyId, d.IssueDate, d.Total, d.PaidAmount, d.WrittenOffAmount, d.ContextId, d.SourceId, d.Number }).FirstOrDefaultAsync(cancellationToken);
			if (doc == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);

			// The 400 rules come before the 409 ones: dates and method.
			var paymentDate = request.PaymentDate ?? today;
			var errors = new Dictionary<string, string[]>();
			if (paymentDate > today) errors["PaymentDate"] = ["PaymentDate must not be after today."];
			else if (doc.StatusId == BillingDocumentStatus.Issued && paymentDate < doc.IssueDate) errors["PaymentDate"] = ["PaymentDate must not be before the invoice's issue date."];
			// Account credit is applied by the issue of a sales order's invoice and Return by the settlement of a return, never recorded by hand.
			if (request.MethodId == BillingPaymentMethod.AccountCredit || request.MethodId == BillingPaymentMethod.Return || !await mRepository.GetQueryable<BillingPaymentMethod>(m => m.Id == request.MethodId).AnyAsync(cancellationToken)) errors["MethodId"] = ["Choose a known payment method."];
			else if (await PlatformPayments.LimitAsync(mRepository, companyId, doc.ContextId, cancellationToken) is { } limited && !limited.Contains(request.MethodId))
				errors["MethodId"] = ["This invoice is paid by credit card, ACH or check."];
			var reference = InvoiceRules.Normalize(request.Reference);
			var note = InvoiceRules.Normalize(request.Note);
			if (CardNumberRule.HoldsFullCard(reference)) errors["Reference"] = [CardNumberRule.FullCardMessage];
			if (CardNumberRule.HoldsFullCard(note)) errors["Note"] = [CardNumberRule.FullCardMessage];
			var detail = PaymentDetails.Check(request.MethodId, request.Details, today, errors);
			if (errors.Count > 0) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.Invalid, errors);
			reference = PaymentDetails.Reference(request.MethodId, detail) ?? reference;
			if (doc.StatusId != BillingDocumentStatus.Issued) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceStatusChanged);
			var amount = request.Amount;
			if (doc.Total - doc.PaidAmount - doc.WrittenOffAmount < amount) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.AmountExceedsBalance);

			var now = mTime.GetUtcNow().UtcDateTime;
			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// (1) The guard, one statement: still issued and the balance still covers the amount. It locks the invoice row, so a second payment waits here and is judged against the committed PaidAmount.
				var rows = await Invoices(companyId).Where(d => d.Id == invoiceId && d.StatusId == BillingDocumentStatus.Issued && d.Total - d.PaidAmount - d.WrittenOffAmount >= amount)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.PaidAmount, d => d.PaidAmount + amount), cancellationToken);
				if (rows != 1)
				{
					var status = await Invoices(companyId).Where(d => d.Id == invoiceId).Select(d => d.StatusId).FirstAsync(cancellationToken);
					failure = status != BillingDocumentStatus.Issued ? InvoiceOutcome.InvoiceStatusChanged : InvoiceOutcome.AmountExceedsBalance;
					return;
				}
				// (2) The number, then the payment and its activity entry, in the same transaction.
				var number = await mNumbers.NextAsync(companyId, BillingDocumentType.Payment, today.Year, cancellationToken);
				var payment = new BillingPayment
				{
					SellerCompanyId = companyId, BuyerCompanyId = doc.BuyerCompanyId, InvoiceId = invoiceId, Number = number, Amount = amount, PaymentDate = paymentDate, MethodId = request.MethodId,
					Reference = reference, Note = note, CreatedByUserId = userId, CreationDate = now,
				};
				mRepository.Create(payment);
				await mRepository.SaveAsync(cancellationToken);
				if (detail != null)
				{
					mRepository.Create(PaymentDetails.Row(payment.Id, detail));
				}
				// Lock order: the invoice (the guard above), then the job.
				if (doc.ContextId == BillingDocumentContext.Job && await JobBilling.LockAsync(mRepository, companyId, doc.SourceId!.Value, cancellationToken) is { } job)
					await JobBilling.SettleAsync(mRepository, job, userId, now, $"Payment {number} for {doc.Number}", cancellationToken);
				mRepository.Create(new BillingDocumentEvent { DocumentId = invoiceId, EventTypeId = BillingDocumentEventType.PaymentRecorded, UserId = userId, CreationDate = now, PaymentId = payment.Id, Amount = amount });
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure);
			return await mInvoices.GetAsync(companyId, invoiceId, cancellationToken);
		}

		public async Task<InvoiceResult<InvoiceDto>> VoidAsync(int companyId, int userId, int invoiceId, int paymentId, InvoiceReasonDto request, CancellationToken cancellationToken)
		{
			var doc = await Invoices(companyId).Where(d => d.Id == invoiceId).AsNoTracking().Select(d => new { d.ContextId, d.SourceId }).FirstOrDefaultAsync(cancellationToken);
			if (doc == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.InvoiceNotFound);
			var payment = await mRepository.GetQueryable<BillingPayment>(p => p.Id == paymentId && p.InvoiceId == invoiceId && p.SellerCompanyId == companyId).AsNoTracking().Select(p => new { p.Amount, p.Number, p.MethodId }).FirstOrDefaultAsync(cancellationToken);
			if (payment == null) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.PaymentNotFound);
			if (payment.MethodId == BillingPaymentMethod.Return) return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.ReturnPayment);
			var amount = payment.Amount;
			var reason = InvoiceRules.Normalize(request.Reason)!;
			if (CardNumberRule.HoldsFullCard(reason))
				return InvoiceResult<InvoiceDto>.Fail(InvoiceOutcome.Invalid, new Dictionary<string, string[]> { ["Reason"] = [CardNumberRule.FullCardMessage] });
			var now = mTime.GetUtcNow().UtcDateTime;
			var db = mRepository.DbContext;
			var failure = InvoiceOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				failure = InvoiceOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// (1) The payment: still valid. Two voids of one payment: the second waits here and matches nothing.
				var rows = await mRepository.GetQueryable<BillingPayment>(p => p.Id == paymentId && p.InvoiceId == invoiceId && p.SellerCompanyId == companyId && !p.IsVoid)
					.ExecuteUpdateAsync(s => s.SetProperty(p => p.IsVoid, true).SetProperty(p => p.VoidedAt, (DateTime?)now).SetProperty(p => p.VoidedByUserId, (int?)userId).SetProperty(p => p.VoidReason, reason), cancellationToken);
				if (rows != 1) { failure = InvoiceOutcome.PaymentStatusChanged; return; }
				// (2) The invoice: still issued (a closed or void invoice keeps its payments). Leaving without a commit rolls the payment void back.
				rows = await Invoices(companyId).Where(d => d.Id == invoiceId && d.StatusId == BillingDocumentStatus.Issued)
					.ExecuteUpdateAsync(s => s.SetProperty(d => d.PaidAmount, d => d.PaidAmount - amount), cancellationToken);
				if (rows != 1) { failure = InvoiceOutcome.InvoiceStatusChanged; return; }
				// What returns gave back or recorded as refunded stays covered by what is left of the payments. The invoice row is locked by the update above.
				var given = await mRepository.GetQueryable<BillingReturn>(r => r.InvoiceId == invoiceId && r.SellerCompanyId == companyId).GroupBy(r => 1)
					.Select(g => new { Credited = g.Sum(r => r.CreditedAmount), Refunded = g.Sum(r => r.RefundAmount) }).FirstOrDefaultAsync(cancellationToken);
				if (given != null && given.Credited + given.Refunded > 0m)
				{
					var left = await mRepository.GetQueryable<BillingPayment>(p => p.InvoiceId == invoiceId && !p.IsVoid && p.MethodId != BillingPaymentMethod.Return).AsNoTracking().Select(p => new { p.MethodId, p.Amount }).ToListAsync(cancellationToken);
					if (given.Credited + given.Refunded > left.Sum(p => p.Amount) || given.Refunded > left.Where(p => p.MethodId != BillingPaymentMethod.AccountCredit).Sum(p => p.Amount)) { failure = InvoiceOutcome.PaymentReturned; return; }
				}
				if (payment.MethodId == BillingPaymentMethod.AccountCredit) await SalesMarks.ReleaseUsedCreditAsync(mRepository, invoiceId, now, cancellationToken);
				mRepository.Create(new BillingDocumentEvent { DocumentId = invoiceId, EventTypeId = BillingDocumentEventType.PaymentVoided, UserId = userId, CreationDate = now, PaymentId = paymentId, Amount = amount, Note = reason });
				await mRepository.SaveAsync(cancellationToken);
				if (doc.ContextId == BillingDocumentContext.Job && await JobBilling.LockAsync(mRepository, companyId, doc.SourceId!.Value, cancellationToken) is { } job)
					await JobBilling.SettleAsync(mRepository, job, userId, now, $"Payment {payment.Number} voided", cancellationToken);
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			if (failure != InvoiceOutcome.Done) return InvoiceResult<InvoiceDto>.Fail(failure);
			return await mInvoices.GetAsync(companyId, invoiceId, cancellationToken);
		}

		private IQueryable<BillingDocument> Invoices(int companyId) => mRepository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Invoice);

		private readonly IRepository mRepository;
		private readonly ICompanySettingsService mSettings;
		private readonly IDocumentNumberService mNumbers;
		private readonly IInvoicesService mInvoices;
		private readonly TimeProvider mTime;
	}
}
