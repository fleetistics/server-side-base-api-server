using api_server.Controllers.migration.Contacts.Dto;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Contacts.Services
{
	/// <summary>The Companies page: a server-paged table, its figures, its filter options and its export, over the companies the caller can see.</summary>
	public interface ICompanyPagesService
	{
		/// <summary>The rule of <c>GetCompanyAsync</c>: the own company, or a company contact the caller sees.</summary>
		Task<bool> CanSeeContactCompanyAsync(int ownerCompanyId, int userId, int companyId, CancellationToken cancellationToken);
		Task<ContactResult<CompanyPageDto>> CompanyPageAsync(int ownerCompanyId, int userId, CompanyPageQuery query, CancellationToken cancellationToken);
		Task<CompanySummaryDto> CompanySummaryAsync(int ownerCompanyId, int userId, CompanyFilterQuery query, CancellationToken cancellationToken);
		Task<CompanyFilterOptionsDto> CompanyFilterOptionsAsync(int ownerCompanyId, int userId, CancellationToken cancellationToken);
		Task<ContactResult<CompanyExportDto>> CompanyExportAsync(int ownerCompanyId, int userId, CompanySortQuery query, CancellationToken cancellationToken);
	}

	public sealed partial class ContactsService : ICompanyPagesService
	{
		private const int MaxCompanyExportRows = 10_000;
		private const decimal LowRevenue = 10_000_000m;
		private const decimal HighRevenue = 25_000_000m;
		private static readonly int[] CompanyPageSizes = { 25, 50, 100 };
		private static readonly string[] CompanySortKeys = { "name", "contact", "city", "vehicles", "employees", "revenue", "status" };

		public Task<bool> CanSeeContactCompanyAsync(int ownerCompanyId, int userId, int companyId, CancellationToken cancellationToken) =>
			CanSeeCompanyAsync(ownerCompanyId, userId, companyId, cancellationToken);

		private sealed class CompanyListRow
		{
			public int Id { get; set; }
			public string Name { get; set; } = "";
			public short StatusId { get; set; }
			public short TypeId { get; set; }
			public string? Industry { get; set; }
			public string? AccountNumber { get; set; }
			public string? City { get; set; }
			public string? State { get; set; }
			public int? FleetVehicles { get; set; }
			public int? Employees { get; set; }
			public decimal? AnnualRevenue { get; set; }
			public int? ContactUserId { get; set; }
			public bool IsPrivate { get; set; }
		}

		private sealed class NamedPerson
		{
			public int Id { get; set; }
			public string? Name { get; set; }
		}

		public async Task<ContactResult<CompanyPageDto>> CompanyPageAsync(int ownerCompanyId, int userId, CompanyPageQuery query, CancellationToken cancellationToken)
		{
			if (!CompanyPageSizes.Contains(query.PageSize)) return ContactResult<CompanyPageDto>.Invalid("A page has 25, 50 or 100 rows.");
			if (query.Page < 1 || query.Page > 1_000_000) return ContactResult<CompanyPageDto>.Invalid("There is no such page.");
			var problem = CompanyQueryProblem(query, query.Sort);
			if (problem != null) return ContactResult<CompanyPageDto>.Invalid(problem);

			var filtered = FilteredCompanies(ownerCompanyId, userId, query);
			var total = await filtered.CountAsync(cancellationToken);
			var rows = await SortedCompanies(filtered, query).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			return ContactResult<CompanyPageDto>.Ok(new CompanyPageDto { Items = await CompanyRowsAsync(rows, cancellationToken), Total = total });
		}

		public async Task<ContactResult<CompanyExportDto>> CompanyExportAsync(int ownerCompanyId, int userId, CompanySortQuery query, CancellationToken cancellationToken)
		{
			var problem = CompanyQueryProblem(query, query.Sort);
			if (problem != null) return ContactResult<CompanyExportDto>.Invalid(problem);
			var rows = await SortedCompanies(FilteredCompanies(ownerCompanyId, userId, query), query).Take(MaxCompanyExportRows + 1).ToListAsync(cancellationToken);
			var more = rows.Count > MaxCompanyExportRows;
			if (more) rows.RemoveAt(MaxCompanyExportRows);
			return ContactResult<CompanyExportDto>.Ok(new CompanyExportDto { Items = await CompanyRowsAsync(rows, cancellationToken), HasMore = more });
		}

		public async Task<CompanySummaryDto> CompanySummaryAsync(int ownerCompanyId, int userId, CompanyFilterQuery query, CancellationToken cancellationToken)
		{
			var all = VisibleCompanyRows(ownerCompanyId, userId);
			var filtered = FilteredCompanies(ownerCompanyId, userId, query);
			return new CompanySummaryDto
			{
				All = await all.CountAsync(cancellationToken),
				Active = await all.CountAsync(r => r.StatusId == CompanyStatus.Active, cancellationToken),
				Matching = await filtered.CountAsync(cancellationToken),
				Vehicles = await filtered.SumAsync(r => (long?)r.FleetVehicles, cancellationToken) ?? 0,
				Revenue = await filtered.SumAsync(r => r.AnnualRevenue, cancellationToken) ?? 0,
			};
		}

		public async Task<CompanyFilterOptionsDto> CompanyFilterOptionsAsync(int ownerCompanyId, int userId, CancellationToken cancellationToken)
		{
			var places = await VisibleCompanyRows(ownerCompanyId, userId)
				.Where(r => r.City != null || r.State != null)
				.Select(r => new { r.City, r.State })
				.Distinct()
				.ToListAsync(cancellationToken);
			return new CompanyFilterOptionsDto
			{
				Places = places.OrderBy(p => p.City, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.State, StringComparer.CurrentCultureIgnoreCase)
					.Select(p => new CompanyPlaceDto { City = p.City, State = p.State }).ToList(),
			};
		}

		private static string? CompanyQueryProblem(CompanyFilterQuery query, string? sort)
		{
			if (sort != null && !CompanySortKeys.Contains(sort)) return "Unknown sort order.";
			return query.Revenue is null or "" or "lt10" or "10to25" or "gt25" ? null : "Unknown revenue range.";
		}

		/// <summary>The company contacts the caller sees (never their own company), with the values the list shows.</summary>
		private IQueryable<CompanyListRow> VisibleCompanyRows(int ownerCompanyId, int userId)
		{
			var links = mRepository.GetQueryable<CompanyContact>(l => l.OwnerCompanyId == ownerCompanyId && (l.OwnerUserId == null || l.OwnerUserId == userId) && l.ContactCompanyId != ownerCompanyId);
			var companies = mRepository.GetQueryable<Company>();
			var infos = mRepository.GetQueryable<CompanyInfo>();
			var jobSites = mRepository.GetQueryable<CompanyLocation>(l => l.IsJobSite);
			var people = mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == ownerCompanyId && (l.OwnerUserId == null || l.OwnerUserId == userId));
			// People private to another user never appear, also not as a stored primary contact.
			var hidden = mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == ownerCompanyId && l.OwnerUserId != null && l.OwnerUserId != userId);
			var active = mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active);

			return from link in links
				   join c in companies on link.ContactCompanyId equals c.Id
				   from i in infos.Where(i => i.CompanyId == c.Id).DefaultIfEmpty()
				   select new CompanyListRow
				   {
					   Id = c.Id,
					   Name = c.Name,
					   StatusId = c.StatusId,
					   TypeId = i!.TypeId ?? CompanyType.Customer,
					   Industry = i!.Industry,
					   AccountNumber = i!.AccountNumber,
					   City = jobSites.Where(l => l.CompanyId == c.Id).OrderBy(l => l.Id).Select(l => l.City).FirstOrDefault(),
					   State = jobSites.Where(l => l.CompanyId == c.Id).OrderBy(l => l.Id).Select(l => l.State).FirstOrDefault(),
					   FleetVehicles = i!.FleetVehicles,
					   Employees = i!.Employees,
					   AnnualRevenue = i!.AnnualRevenue,
					   ContactUserId = i!.PrimaryContactUserId != null && !hidden.Any(h => h.ContactUserId == i!.PrimaryContactUserId)
						   ? i!.PrimaryContactUserId
						   : people.Where(p => p.ContactCompanyId == c.Id && active.Any(u => u.Id == p.ContactUserId)).OrderBy(p => p.ContactUserId).Select(p => (int?)p.ContactUserId).FirstOrDefault(),
					   IsPrivate = link.OwnerUserId != null,
				   };
		}

		/// <summary>The one filter of the table, the figures and the export.</summary>
		private IQueryable<CompanyListRow> FilteredCompanies(int ownerCompanyId, int userId, CompanyFilterQuery query)
		{
			var rows = VisibleCompanyRows(ownerCompanyId, userId);
			if (query.Type is short type) rows = rows.Where(r => r.TypeId == type);
			if (query.Status is short status)
			{
				// The list shows Active, Archived, and everything else as Suspended.
				rows = status == CompanyStatus.Suspended
					? rows.Where(r => r.StatusId != CompanyStatus.Active && r.StatusId != CompanyStatus.Archived)
					: rows.Where(r => r.StatusId == status);
			}
			if (query.Revenue == "lt10") rows = rows.Where(r => r.AnnualRevenue < LowRevenue);
			else if (query.Revenue == "10to25") rows = rows.Where(r => r.AnnualRevenue >= LowRevenue && r.AnnualRevenue < HighRevenue);
			else if (query.Revenue == "gt25") rows = rows.Where(r => r.AnnualRevenue >= HighRevenue);
			var city = Blank(query.City);
			var state = Blank(query.State);
			if (city != null || state != null) rows = rows.Where(r => r.City == city && r.State == state);

			var text = query.Search?.Trim();
			if (!string.IsNullOrEmpty(text))
			{
				var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				var people = mRepository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == ownerCompanyId && (l.OwnerUserId == null || l.OwnerUserId == userId));
				var names = NamedPeople(withArchived: false);
				// Some columns have a case-insensitive collation, which ILIKE refuses: they are compared with the default one.
				rows = rows.Where(r =>
					EF.Functions.ILike(EF.Functions.Collate(r.Name, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(r.Industry!, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(r.City!, "default"), like, "\\")
					|| EF.Functions.ILike(EF.Functions.Collate(r.AccountNumber!, "default"), like, "\\")
					|| people.Any(p => p.ContactCompanyId == r.Id && names.Any(n => n.Id == p.ContactUserId && EF.Functions.ILike(EF.Functions.Collate(n.Name!, "default"), like, "\\"))));
			}
			return rows;
		}

		/// <summary>The display names of users as a query, by the rule of <c>PersonName</c>.</summary>
		private IQueryable<NamedPerson> NamedPeople(bool withArchived)
		{
			var infos = mRepository.GetQueryable<UserInfo>();
			var users = mRepository.GetQueryable<User>();
			if (!withArchived) users = users.Where(u => u.StatusId != UserStatus.Archived);
			return from u in users
				   from i in infos.Where(i => i.UserId == u.Id).DefaultIfEmpty()
				   select new NamedPerson
				   {
					   Id = u.Id,
					   Name = ((i!.FirstName ?? "") + " " + (i!.LastName ?? "")).Trim() != "" ? ((i!.FirstName ?? "") + " " + (i!.LastName ?? "")).Trim()
						   : (u.DisplayName ?? "").Trim() != "" ? u.DisplayName
						   : ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim() != "" ? ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim()
						   : u.UserName,
				   };
		}

		private IQueryable<CompanyListRow> SortedCompanies(IQueryable<CompanyListRow> rows, CompanySortQuery query)
		{
			var down = query.Descending;
			IOrderedQueryable<CompanyListRow> Then<TKey>(IOrderedQueryable<CompanyListRow> ordered, System.Linq.Expressions.Expression<Func<CompanyListRow, TKey>> key) =>
				down ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
			IOrderedQueryable<CompanyListRow> By<TKey>(System.Linq.Expressions.Expression<Func<CompanyListRow, TKey>> key) => down ? rows.OrderByDescending(key) : rows.OrderBy(key);

			var names = NamedPeople(withArchived: true);
			// Empty values come last in both directions.
			var ordered = query.Sort switch
			{
				"contact" => Then(rows.OrderBy(r => r.ContactUserId == null), r => names.Where(n => n.Id == r.ContactUserId).Select(n => n.Name).FirstOrDefault()),
				"city" => Then(Then(rows.OrderBy(r => r.City == null), r => r.City), r => r.State),
				"vehicles" => Then(rows.OrderBy(r => r.FleetVehicles == null), r => r.FleetVehicles),
				"employees" => Then(rows.OrderBy(r => r.Employees == null), r => r.Employees),
				"revenue" => Then(rows.OrderBy(r => r.AnnualRevenue == null), r => r.AnnualRevenue),
				// In the order of the shown words: Active, Archived, Suspended.
				"status" => By(r => r.StatusId == CompanyStatus.Active ? 0 : r.StatusId == CompanyStatus.Archived ? 1 : 2),
				_ => By(r => r.Name),
			};
			return ordered.ThenBy(r => r.Id);
		}

		private async Task<List<CompanyPageRowDto>> CompanyRowsAsync(List<CompanyListRow> rows, CancellationToken cancellationToken)
		{
			var ids = rows.Where(r => r.ContactUserId != null).Select(r => r.ContactUserId!.Value).Distinct().ToList();
			var people = await PeopleNamesAsync(ids, cancellationToken);
			var emails = await mRepository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking().Select(u => new { u.Id, u.Email }).ToDictionaryAsync(u => u.Id, u => u.Email, cancellationToken);
			return rows.Select(r =>
			{
				var person = r.ContactUserId is int pid && people.TryGetValue(pid, out var p) ? p : default;
				return new CompanyPageRowDto
				{
					Id = r.Id,
					Name = r.Name,
					TypeId = r.TypeId,
					Industry = r.Industry,
					AccountNumber = r.AccountNumber,
					StatusId = r.StatusId,
					City = r.City,
					State = r.State,
					FleetVehicles = r.FleetVehicles,
					Employees = r.Employees,
					AnnualRevenue = r.AnnualRevenue,
					ContactUserId = r.ContactUserId,
					ContactName = person.Name,
					ContactTitle = person.Title,
					ContactEmail = r.ContactUserId is int id ? emails.GetValueOrDefault(id) : null,
					IsPrivate = r.IsPrivate,
				};
			}).ToList();
		}
	}
}
