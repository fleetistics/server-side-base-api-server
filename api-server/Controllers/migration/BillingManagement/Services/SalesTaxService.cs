using System.Globalization;
using System.Text;
using api_server.AccountManagement;
using api_server.CompanySettings;
using db_model.AuditLogs;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public enum SalesTaxOutcome { Done, Invalid, Changed, NothingChanged, NoCompany }

	public sealed record SalesTaxResult(SalesTaxOutcome Outcome, SalesTaxSettingsDto? Value = null, IReadOnlyDictionary<string, string[]>? Errors = null);

	public interface ISalesTaxService
	{
		Task<SalesTaxSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken);
		Task<SalesTaxResult> SaveAsync(int companyId, int userId, int sessionId, string? ip, SalesTaxSaveDto request, CancellationToken cancellationToken);
		Task<SalesTaxLogDto> LogAsync(int companyId, bool all, CancellationToken cancellationToken);
		Task<SalesTaxReportDto> ReportAsync(int companyId, SalesTaxReportQuery query, CancellationToken cancellationToken);
		Task<(byte[] Content, string FileName)> ExportAsync(int companyId, SalesTaxReportQuery query, CancellationToken cancellationToken);
	}

	/// <summary>The sales tax settings of the caller's company, the log of who saved them and the report of its taxed invoices.</summary>
	public class SalesTaxService(IRepository repository, ICompanySettingsService settings, TimeProvider time) : ISalesTaxService
	{
		private const int LockClass = 0x53544158; // "STAX"
		public const string TextVersion = "2026-12-29";
		private const int PageSize = 25;
		private const int LogFirst = 25;

		private static string Statement(string company) =>
			$"{company} is responsible for all sales taxes on its invoices, including which states and items are taxed, state and local tax rates, filing and payment, and any errors or omissions. "
			+ "The rates shown here are a convenience, not tax advice, and may be wrong or out of date. The Terms of this website apply.";

		private async Task<string> CompanyNameAsync(int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) ?? "";

		public async Task<SalesTaxSettingsDto> GetAsync(int companyId, CancellationToken cancellationToken)
		{
			var name = await CompanyNameAsync(companyId, cancellationToken);
			var row = await repository.GetQueryable<BillingTaxSettings>(s => s.CompanyId == companyId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			var states = await repository.GetQueryable<BillingTaxState>(s => s.CompanyId == companyId).AsNoTracking().ToDictionaryAsync(s => s.Code, cancellationToken);
			var places = await repository.GetQueryable<BillingTaxLocalRate>(r => r.CompanyId == companyId).AsNoTracking().OrderBy(r => r.State).ThenBy(r => r.Place).ToListAsync(cancellationToken);
			return new SalesTaxSettingsDto
			{
				CompanyName = name, Statement = Statement(name), TextVersion = TextVersion, Version = row == null ? 0 : DocumentRules.VersionOf(row.LatestUpdate),
				Started = row?.StartedAt != null, LastConfirmedAt = row?.LastConfirmedAt,
				States = SalesTaxRules.States.Select(s => new SalesTaxStateDto { Code = s.Code, Name = s.Name, HasLocal = s.HasLocal, IsOn = states.GetValueOrDefault(s.Code)?.IsOn ?? false, Rate = states.GetValueOrDefault(s.Code)?.Rate }).ToList(),
				Places = places.Select(p => new SalesTaxPlaceDto { State = p.State, Place = p.Place, Rate = p.Rate }).ToList(),
			};
		}

		private static bool RateOk(decimal rate) => rate >= 0m && rate <= BillingTaxLimits.RateMax && decimal.Round(rate, 3) == rate;

		private const string RateText = "Enter a rate from 0 to 25.";

		private static Dictionary<string, string[]> Check(SalesTaxSaveDto request)
		{
			var errors = new Dictionary<string, string[]>();
			if (!request.Agreed) errors[nameof(request.Agreed)] = ["Tick I agree to save."];
			if (request.TextVersion != TextVersion) errors[nameof(request.TextVersion)] = ["The terms changed. Reload the page and read them again."];
			var codes = new HashSet<string>();
			for (var i = 0; i < request.States.Count; i++)
			{
				var s = request.States[i];
				if (SalesTaxRules.Find(s.Code) == null || !codes.Add(s.Code)) errors[$"States[{i}].Code"] = ["Unknown or repeated state."];
				else if (s.Rate is { } rate && !RateOk(rate)) errors[$"States[{i}].Rate"] = [RateText];
				else if (s.IsOn && s.Rate == null) errors[$"States[{i}].Rate"] = [RateText];
			}
			var places = new HashSet<(string, string)>();
			for (var i = 0; i < request.Places.Count; i++)
			{
				var p = request.Places[i];
				var key = SalesTaxRules.PlaceKey(p.Place);
				if (SalesTaxRules.Find(p.State) is not { HasLocal: true }) errors[$"Places[{i}].State"] = ["This state has no local sales tax."];
				else if (key.Length == 0 || key == SalesTaxRules.NoPlace || p.Place.Trim().Length > BillingTaxLimits.Place) errors[$"Places[{i}].Place"] = ["Enter a county, city or ZIP code."];
				else if (!places.Add((p.State, key))) errors[$"Places[{i}].Place"] = [$"{p.Place.Trim()} is already in the list."];
				else if (!RateOk(p.Rate)) errors[$"Places[{i}].Rate"] = [RateText];
			}
			return errors;
		}

		public async Task<SalesTaxResult> SaveAsync(int companyId, int userId, int sessionId, string? ip, SalesTaxSaveDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new(SalesTaxOutcome.NoCompany);
			var errors = Check(request);
			if (errors.Count > 0) return new(SalesTaxOutcome.Invalid, Errors: errors);
			var name = await CompanyNameAsync(companyId, cancellationToken);
			var db = repository.DbContext;
			var outcome = SalesTaxOutcome.Done;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				outcome = SalesTaxOutcome.Done;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				var row = await repository.GetQueryable<BillingTaxSettings>(s => s.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
				if (request.Version != (row == null ? 0 : DocumentRules.VersionOf(row.LatestUpdate))) { outcome = SalesTaxOutcome.Changed; return; }

				var changes = new List<string>();
				var states = await repository.GetQueryable<BillingTaxState>(s => s.CompanyId == companyId).ToDictionaryAsync(s => s.Code, cancellationToken);
				var wanted = request.States.ToDictionary(s => s.Code);
				var anyOn = false;
				foreach (var state in SalesTaxRules.States)
				{
					var stored = states.GetValueOrDefault(state.Code);
					if (!wanted.TryGetValue(state.Code, out var to)) continue;
					var wasOn = stored?.IsOn ?? false;
					var was = stored?.Rate;
					anyOn |= to.IsOn;
					if (wasOn != to.IsOn) changes.Add($"{state.Name} turned {(to.IsOn ? $"on at {SalesTaxRules.Percent(to.Rate!.Value)}" : "off")}");
					else if (was != to.Rate)
						changes.Add(was == null ? $"{state.Name} rate set to {SalesTaxRules.Percent(to.Rate!.Value)}" : to.Rate == null ? $"{state.Name} rate removed"
							: $"{state.Name} {SalesTaxRules.Percent(was.Value)} → {SalesTaxRules.Percent(to.Rate.Value)}");
					else continue;
					if (stored == null)
					{
						stored = new BillingTaxState { CompanyId = companyId, Code = state.Code };
						repository.Create(stored);
					}
					stored.IsOn = to.IsOn;
					stored.Rate = to.Rate;
				}

				var places = (await repository.GetQueryable<BillingTaxLocalRate>(r => r.CompanyId == companyId).ToListAsync(cancellationToken)).ToDictionary(p => (p.State, p.PlaceKey));
				var kept = new HashSet<(string, string)>();
				foreach (var to in request.Places)
				{
					var key = (to.State, SalesTaxRules.PlaceKey(to.Place));
					kept.Add(key);
					if (places.TryGetValue(key, out var stored))
					{
						if (stored.Rate == to.Rate) continue;
						changes.Add($"{stored.Place}, {stored.State} {SalesTaxRules.Percent(stored.Rate)} → {SalesTaxRules.Percent(to.Rate)}");
						stored.Rate = to.Rate;
					}
					else
					{
						repository.Create(new BillingTaxLocalRate { CompanyId = companyId, State = to.State, Place = to.Place.Trim(), PlaceKey = key.Item2, Rate = to.Rate });
						changes.Add($"{to.Place.Trim()}, {to.State} added at {SalesTaxRules.Percent(to.Rate)}");
					}
				}
				var removed = places.Where(p => !kept.Contains(p.Key)).Select(p => p.Value).ToList();
				if (removed.Count > 0)
				{
					changes.AddRange(removed.OrderBy(p => p.State).ThenBy(p => p.Place).Select(p => $"{p.Place}, {p.State} removed"));
					var ids = removed.Select(p => p.Id).ToList();
					await repository.GetQueryable<BillingTaxLocalRate>(r => r.CompanyId == companyId && ids.Contains(r.Id)).ExecuteDeleteAsync(cancellationToken);
					foreach (var p in removed) db.Entry(p).State = EntityState.Detached;
				}
				if (changes.Count == 0) { outcome = SalesTaxOutcome.NothingChanged; return; }

				if (row == null)
				{
					row = new BillingTaxSettings { CompanyId = companyId };
					repository.Create(row);
				}
				row.LastConfirmedAt = now;
				// Set with the first state switched on and never cleared.
				if (anyOn) row.StartedAt ??= now;
				var statement = Statement(name);
				repository.Create(new BillingTaxAcknowledgment
				{
					CompanyId = companyId, UserId = userId, CreationDate = now, Ip = ip is { Length: > BillingTaxLimits.Ip } ? ip[..BillingTaxLimits.Ip] : ip,
					TextVersion = TextVersion, Statement = statement.Length > BillingTaxLimits.Statement ? statement[..BillingTaxLimits.Statement] : statement, Changes = string.Join('\n', changes),
				});
				PaymentSettings.Audit(repository, userId, companyId, sessionId, now, AuditActionTypeSeed.SalesTaxSettingsSaved, $"Sales tax settings saved: {string.Join(" · ", changes)}", new { changes });
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return outcome == SalesTaxOutcome.Done ? new(outcome, await GetAsync(companyId, cancellationToken)) : new(outcome);
		}

		public async Task<SalesTaxLogDto> LogAsync(int companyId, bool all, CancellationToken cancellationToken)
		{
			var rows = repository.GetQueryable<BillingTaxAcknowledgment>(a => a.CompanyId == companyId).AsNoTracking();
			var total = await rows.CountAsync(cancellationToken);
			var newest = rows.OrderByDescending(a => a.Id);
			var found = await (all ? newest : newest.Take(LogFirst)).ToListAsync(cancellationToken);
			var ids = found.Select(a => a.UserId).Distinct().ToList();
			var people = await (from u in repository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking()
								join i0 in repository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
								from i in infos.DefaultIfEmpty()
								select new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).ToListAsync(cancellationToken);
			var names = people.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => QuoteRules.PersonName(g.First().InfoFirst, g.First().InfoLast, g.First().DisplayName, g.First().FirstName, g.First().LastName, g.First().UserName));
			return new SalesTaxLogDto
			{
				Total = total,
				Rows = found.Select(a => new SalesTaxLogRowDto
				{
					Id = a.Id, At = a.CreationDate, UserId = a.UserId, UserName = names.GetValueOrDefault(a.UserId) ?? "", Ip = a.Ip, TextVersion = a.TextVersion, Changes = a.Changes.Split('\n').ToList(),
				}).ToList(),
			};
		}

		private sealed record Period(string Id, int Year, DateOnly From, DateOnly To);

		private static Period PeriodOf(string? id, int? year, DateOnly today)
		{
			var chosen = year is >= 2000 && year <= today.Year ? year.Value : today.Year;
			static Period Span(string id, int year, int first, int last) => new(id, year, new DateOnly(year, first, 1), new DateOnly(year, last, DateTime.DaysInMonth(year, last)));
			switch (id)
			{
				case "last-month":
					var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
					return Span(id, month.Year, month.Month, month.Month);
				case "q1" or "q2" or "q3" or "q4":
					var quarter = id[1] - '0';
					return Span(id, chosen, quarter * 3 - 2, quarter * 3);
				case "ytd": return new Period(id, today.Year, new DateOnly(today.Year, 1, 1), today);
				default: return Span("this-year", today.Year, 1, 12);
			}
		}

		private async Task<(Period Period, DateOnly Today, IQueryable<ReportRow> Rows)> ReportRowsAsync(int companyId, SalesTaxReportQuery query, CancellationToken cancellationToken)
		{
			var today = CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _);
			var period = PeriodOf(query.Period, query.Year, today);
			var from = period.From;
			var to = period.To;
			var documents = repository.GetQueryable<BillingDocument>(d => d.SellerCompanyId == companyId && d.DocumentTypeId == BillingDocumentType.Invoice
				&& (d.StatusId == BillingDocumentStatus.Issued || d.StatusId == BillingDocumentStatus.Closed) && d.TaxAmount > 0m && d.IssueDate >= from && d.IssueDate <= to).AsNoTracking();
			var rows = from d in documents
					   join c in repository.GetQueryable<Company>().AsNoTracking() on d.BuyerCompanyId equals c.Id
					   join t0 in repository.GetQueryable<BillingInvoiceTax>().AsNoTracking() on d.Id equals t0.DocumentId into taxes
					   from t in taxes.DefaultIfEmpty()
					   select new ReportRow
					   {
						   Id = d.Id, Date = d.IssueDate, Number = d.Number, Company = c.Name, State = t == null ? null : t.State, Total = d.Total,
						   StateTax = t == null ? null : t.StateAmount, LocalTax = t == null ? null : t.LocalAmount, Tax = d.TaxAmount,
					   };
			var search = query.Search?.Trim();
			if (!string.IsNullOrEmpty(search))
			{
				var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				rows = rows.Where(r => EF.Functions.ILike(r.Company, pattern, "\\"));
			}
			return (period, today, rows);
		}

		private sealed class ReportRow
		{
			public int Id { get; set; }
			public DateOnly Date { get; set; }
			public string Number { get; set; } = "";
			public string Company { get; set; } = "";
			public string? State { get; set; }
			public decimal Total { get; set; }
			public decimal? StateTax { get; set; }
			public decimal? LocalTax { get; set; }
			public decimal Tax { get; set; }
		}

		public async Task<SalesTaxReportDto> ReportAsync(int companyId, SalesTaxReportQuery query, CancellationToken cancellationToken)
		{
			var (period, _, rows) = await ReportRowsAsync(companyId, query, cancellationToken);
			var sums = await rows.GroupBy(_ => 1).Select(g => new { Count = g.Count(), Total = g.Sum(r => r.Total), Tax = g.Sum(r => r.Tax) }).FirstOrDefaultAsync(cancellationToken);
			var ordered = rows.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id);
			var page = Math.Max(1, query.Page ?? 1);
			var found = await (query.All ? ordered : ordered.Skip((int)Math.Min(int.MaxValue, (long)(page - 1) * PageSize)).Take(PageSize)).ToListAsync(cancellationToken);
			return new SalesTaxReportDto
			{
				CompanyName = await CompanyNameAsync(companyId, cancellationToken), Period = period.Id, Year = period.Year, From = period.From, To = period.To,
				Total = sums?.Count ?? 0, PageSize = PageSize, InvoiceTotal = sums?.Total ?? 0m, SalesTax = sums?.Tax ?? 0m,
				Rows = found.Select(r => new SalesTaxReportRowDto
				{
					InvoiceId = r.Id, Date = r.Date, Number = r.Number, CompanyName = r.Company, State = r.State, InvoiceTotal = r.Total, StateTax = r.StateTax, LocalTax = r.LocalTax, SalesTax = r.Tax,
				}).ToList(),
			};
		}

		public async Task<(byte[] Content, string FileName)> ExportAsync(int companyId, SalesTaxReportQuery query, CancellationToken cancellationToken)
		{
			var (period, today, rows) = await ReportRowsAsync(companyId, query, cancellationToken);
			var found = await rows.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).ToListAsync(cancellationToken);
			var csv = new StringBuilder("Date,Invoice,Company,State,Invoice total,State tax,Local tax,Sales tax\r\n");
			static string Money(decimal? value) => value is { } v ? PurchaseRules.CsvMoney(v) : "";
			foreach (var r in found)
				csv.Append(string.Join(',', PurchaseRules.CsvDate(r.Date), PurchaseRules.CsvField(r.Number), PurchaseRules.CsvField(r.Company), PurchaseRules.CsvField(r.State),
					PurchaseRules.CsvMoney(r.Total), Money(r.StateTax), Money(r.LocalTax), PurchaseRules.CsvMoney(r.Tax))).Append("\r\n");
			csv.Append(string.Join(',', "Total", "", "", "", PurchaseRules.CsvMoney(found.Sum(r => r.Total)), Money(found.Sum(r => r.StateTax ?? 0m)), Money(found.Sum(r => r.LocalTax ?? 0m)),
				PurchaseRules.CsvMoney(found.Sum(r => r.Tax)))).Append("\r\n");
			return (new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), string.Create(CultureInfo.InvariantCulture, $"sales-tax-{period.From:yyyy-MM-dd}-{period.To:yyyy-MM-dd}.csv"));
		}
	}
}
