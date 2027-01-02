using System.Globalization;
using System.Text;
using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.Inventory;
using db_model.BillingManagement;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	public interface IJobPaymentService
	{
		Task<JobPaymentPageDto> ListAsync(int companyId, short? methodId, bool thisMonth, bool counted, string? search, int page, CancellationToken cancellationToken);
		Task<JobPaymentSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>All rows of the same filters as CSV.</summary>
		Task<byte[]> ExportAsync(int companyId, short? methodId, bool thisMonth, bool counted, string? search, CancellationToken cancellationToken);
	}

	public sealed class JobPaymentService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : IJobPaymentService
	{
		private const int PageSize = 50;

		private sealed class Row
		{
			public required BillingPayment Payment { get; set; }
			public required BillingDocument Invoice { get; set; }
			public required Job Job { get; set; }
			public required string MethodName { get; set; }
		}

		private IQueryable<BillingPayment> Payments(int companyId) => repository.GetQueryable<BillingPayment>(p => p.SellerCompanyId == companyId).AsNoTracking();

		/// <summary>The seller's payments of job invoices, each with its invoice and job.</summary>
		private IQueryable<Row> Rows(int companyId) =>
			from p in Payments(companyId)
			join d in JobBilling.Invoices(repository, companyId).AsNoTracking() on p.InvoiceId equals d.Id
			join j in repository.GetQueryable<Job>(j => j.CompanyId == companyId).AsNoTracking() on d.SourceId equals (int?)j.Id
			join m in repository.GetQueryable<BillingPaymentMethod>().AsNoTracking() on p.MethodId equals m.Id
			select new Row { Payment = p, Invoice = d, Job = j, MethodName = m.Name };

		/// <summary>Account credit is not money received: the summary's figures leave it and void payments out; the list and the export name both.</summary>
		private static IQueryable<Row> Counted(IQueryable<Row> rows) => rows.Where(r => !r.Payment.IsVoid && r.Payment.MethodId != BillingPaymentMethod.AccountCredit && r.Payment.MethodId != BillingPaymentMethod.Return);

		/// <summary>The company's current calendar month.</summary>
		private async Task<IQueryable<Row>> ThisMonthAsync(IQueryable<Row> rows, int companyId, CancellationToken cancellationToken)
		{
			var today = CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);
			var from = DocumentRules.FirstOfMonth(today);
			var to = from.AddMonths(1);
			return rows.Where(r => r.Payment.PaymentDate >= from && r.Payment.PaymentDate < to);
		}

		private async Task<IQueryable<Row>> MatchingAsync(int companyId, short? methodId, bool thisMonth, bool counted, string? search, CancellationToken cancellationToken)
		{
			var rows = Rows(companyId);
			if (counted) rows = Counted(rows);
			if (thisMonth) rows = await ThisMonthAsync(rows, companyId, cancellationToken);
			if (methodId != null) rows = rows.Where(r => r.Payment.MethodId == methodId);
			if (JobText.Clean(search) is not { } text) return rows;
			var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
			// "JOB-1001" or "1001" finds the job's number.
			var digits = text.StartsWith("JOB-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
			var number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
			return rows.Where(r => r.Job.Number == number
				|| EF.Functions.ILike(EF.Functions.Collate(r.Payment.Number, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Invoice.Number, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Invoice.BuyerName!, "default"), like, "\\")
				|| EF.Functions.ILike(EF.Functions.Collate(r.Job.Title, "default"), like, "\\"));
		}

		private static IQueryable<JobPaymentRowDto> Ordered(IQueryable<Row> rows) =>
			rows.OrderByDescending(r => r.Payment.PaymentDate).ThenByDescending(r => r.Payment.Id).Select(r => new JobPaymentRowDto
			{
				Id = r.Payment.Id, Number = r.Payment.Number, Amount = r.Payment.Amount, PaymentDate = r.Payment.PaymentDate, MethodId = r.Payment.MethodId, MethodName = r.MethodName,
				Reference = r.Payment.Reference, IsVoid = r.Payment.IsVoid, VoidReason = r.Payment.VoidReason, InvoiceId = r.Invoice.Id, InvoiceNumber = r.Invoice.Number,
				CustomerName = r.Invoice.BuyerName ?? "", JobId = r.Job.Id, JobNumber = r.Job.Number, JobTitle = r.Job.Title,
			});

		public async Task<JobPaymentPageDto> ListAsync(int companyId, short? methodId, bool thisMonth, bool counted, string? search, int page, CancellationToken cancellationToken)
		{
			var rows = await MatchingAsync(companyId, methodId, thisMonth, counted, search, cancellationToken);
			return new JobPaymentPageDto
			{
				// The order comes before the projection, so it is applied to the columns.
				Items = await Ordered(rows).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken),
				TotalMatching = await rows.CountAsync(cancellationToken),
				All = await Rows(companyId).CountAsync(cancellationToken),
				Page = page, PageSize = PageSize,
			};
		}

		public async Task<JobPaymentSummaryDto> SummaryAsync(int companyId, CancellationToken cancellationToken)
		{
			var valid = Counted(Rows(companyId));
			var methods = await valid.GroupBy(r => new { r.Payment.MethodId, r.MethodName })
				.Select(g => new { g.Key.MethodId, g.Key.MethodName, Amount = g.Sum(r => r.Payment.Amount), Count = g.Count() }).ToListAsync(cancellationToken);
			var month = await (await ThisMonthAsync(valid, companyId, cancellationToken)).GroupBy(r => 1)
				.Select(g => new { Amount = g.Sum(r => r.Payment.Amount), Count = g.Count() }).FirstOrDefaultAsync(cancellationToken);
			var total = methods.Sum(m => m.Amount);
			var count = methods.Sum(m => m.Count);
			var top = methods.OrderByDescending(m => m.Amount).ThenBy(m => m.MethodId).FirstOrDefault();
			return new JobPaymentSummaryDto
			{
				Total = total, Count = count, MonthTotal = month?.Amount ?? 0m, MonthCount = month?.Count ?? 0,
				Average = count == 0 ? 0m : Math.Round(total / count, 2, MidpointRounding.AwayFromZero), TopMethodId = top?.MethodId, TopMethodName = top?.MethodName, TopMethodAmount = top?.Amount ?? 0m,
			};
		}

		public async Task<byte[]> ExportAsync(int companyId, short? methodId, bool thisMonth, bool counted, string? search, CancellationToken cancellationToken)
		{
			var rows = await Ordered(await MatchingAsync(companyId, methodId, thisMonth, counted, search, cancellationToken)).ToListAsync(cancellationToken);
			var csv = new StringBuilder("Payment,Invoice,Customer,Job,Job Title,Amount,Method,Date,Reference,Status,Void Reason\r\n");
			foreach (var r in rows)
			{
				csv.AppendJoin(',', new[]
				{
					r.Number, r.InvoiceNumber, r.CustomerName, string.Create(CultureInfo.InvariantCulture, $"JOB-{r.JobNumber}"), r.JobTitle, r.Amount.ToString("0.00", CultureInfo.InvariantCulture),
					r.MethodName, r.PaymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.Reference, r.IsVoid ? "Void" : "Valid", r.VoidReason,
				}.Select(StockService.CsvField)).Append("\r\n");
			}
			// With the byte order mark, so that a spreadsheet reads it as UTF-8.
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}
	}
}
