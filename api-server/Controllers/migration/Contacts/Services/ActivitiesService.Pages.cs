using api_server.Controllers.Contacts.Dto;
using api_server.Controllers.migration.Contacts.Dto;
using db_model.Companies;
using db_model.Contacts;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Contacts.Services
{
	/// <summary>The Activities page: a server-paged table, its figures, its filter options and its export, over the activities the caller can see.</summary>
	public interface IActivityPagesService
	{
		Task<ContactResult<ActivityPageDto>> PageAsync(int ownerCompanyId, int userId, ActivityPageQuery query, CancellationToken cancellationToken);
		Task<ActivitySummaryDto> SummaryAsync(int ownerCompanyId, int userId, ActivitySummaryQuery query, CancellationToken cancellationToken);
		Task<ActivityFilterOptionsDto> FilterOptionsAsync(int ownerCompanyId, int userId, CancellationToken cancellationToken);
		Task<ContactResult<ActivityExportDto>> ExportAsync(int ownerCompanyId, int userId, ActivitySortQuery query, CancellationToken cancellationToken);
	}

	public sealed partial class ActivitiesService : IActivityPagesService
	{
		private const int MaxExportRows = 10_000;
		private static readonly int[] PageSizes = { 25, 50, 100 };
		private static readonly string[] SortKeys = { "date", "type", "subject", "company", "contact", "creator", "priority", "status" };

		/// <summary>A filter a figure leaves out.</summary>
		private enum Facet { None, Types, Creators, Companies, Priorities }

		private sealed class PersonName
		{
			public int Id { get; set; }
			public string? Name { get; set; }
		}

		public async Task<ContactResult<ActivityPageDto>> PageAsync(int ownerCompanyId, int userId, ActivityPageQuery query, CancellationToken cancellationToken)
		{
			if (!PageSizes.Contains(query.PageSize)) return ContactResult<ActivityPageDto>.Invalid("A page has 25, 50 or 100 rows.");
			if (query.Page < 1 || query.Page > 1_000_000) return ContactResult<ActivityPageDto>.Invalid("There is no such page.");
			var sort = query.Sort ?? "date";
			if (!SortKeys.Contains(sort)) return ContactResult<ActivityPageDto>.Invalid("Unknown sort order.");

			var filtered = Filtered(ownerCompanyId, userId, query);
			var total = await filtered.CountAsync(cancellationToken);
			var items = await Sorted(filtered, sort, query.Descending).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
			return ContactResult<ActivityPageDto>.Ok(new ActivityPageDto { Items = await ToDtosAsync(items, cancellationToken), Total = total });
		}

		public async Task<ContactResult<ActivityExportDto>> ExportAsync(int ownerCompanyId, int userId, ActivitySortQuery query, CancellationToken cancellationToken)
		{
			var sort = query.Sort ?? "date";
			if (!SortKeys.Contains(sort)) return ContactResult<ActivityExportDto>.Invalid("Unknown sort order.");
			var items = await Sorted(Filtered(ownerCompanyId, userId, query), sort, query.Descending).Take(MaxExportRows + 1).ToListAsync(cancellationToken);
			var more = items.Count > MaxExportRows;
			if (more) items.RemoveAt(MaxExportRows);
			return ContactResult<ActivityExportDto>.Ok(new ActivityExportDto { Items = await ToDtosAsync(items, cancellationToken), HasMore = more });
		}

		public async Task<ActivitySummaryDto> SummaryAsync(int ownerCompanyId, int userId, ActivitySummaryQuery query, CancellationToken cancellationToken)
		{
			// Total and the trend count the period alone.
			var total = await InPeriod(VisibleActivities(ownerCompanyId, userId), query.From, query.To).CountAsync(cancellationToken);
			int? previous = query.PreviousFrom is long from && query.PreviousTo is long to
				? await InPeriod(VisibleActivities(ownerCompanyId, userId), from, to).CountAsync(cancellationToken)
				: null;
			var high = await Filtered(ownerCompanyId, userId, query, Facet.Priorities).CountAsync(a => a.PriorityId == ActivityPriority.High, cancellationToken);
			var byType = await Filtered(ownerCompanyId, userId, query, Facet.Types).GroupBy(a => a.TypeId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

			return new ActivitySummaryDto
			{
				Total = total,
				PreviousTotal = previous,
				HighPriority = high,
				ByType = byType.OrderByDescending(g => g.Count).ThenBy(g => g.Key).Select(g => new ActivityCountDto { Id = g.Key, Count = g.Count }).ToList(),
				ByCreator = await ByCreatorAsync(Filtered(ownerCompanyId, userId, query, Facet.Creators), cancellationToken),
				ByCompany = await ByCompanyAsync(Filtered(ownerCompanyId, userId, query, Facet.Companies), cancellationToken),
			};
		}

		public async Task<ActivityFilterOptionsDto> FilterOptionsAsync(int ownerCompanyId, int userId, CancellationToken cancellationToken)
		{
			var visible = VisibleActivities(ownerCompanyId, userId);
			return new ActivityFilterOptionsDto
			{
				Creators = (await ByCreatorAsync(visible, cancellationToken)).Where(c => c.Id != null).ToList(),
				Companies = (await ByCompanyAsync(visible, cancellationToken)).Where(c => c.Id != null).ToList(),
			};
		}

		private async Task<List<ActivityCountDto>> ByCreatorAsync(IQueryable<Activity> activities, CancellationToken cancellationToken)
		{
			var groups = await activities.GroupBy(a => a.CreatedByUserId).Select(g => new { Id = (int?)g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var names = await UserNamesAsync(groups.Where(g => g.Id != null).Select(g => g.Id!.Value), cancellationToken);
			return ByCount(groups.Select(g => new ActivityCountDto { Id = g.Id, Name = g.Id is int id ? names.GetValueOrDefault(id) : null, Count = g.Count }));
		}

		private async Task<List<ActivityCountDto>> ByCompanyAsync(IQueryable<Activity> activities, CancellationToken cancellationToken)
		{
			var groups = await activities.GroupBy(a => a.CompanyId).Select(g => new { Id = (int?)g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
			var ids = groups.Where(g => g.Id != null).Select(g => g.Id!.Value).ToList();
			var names = await mRepository.GetQueryable<Company>(c => ids.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			return ByCount(groups.Select(g => new ActivityCountDto { Id = g.Id, Name = g.Id is int id ? names.GetValueOrDefault(id) : null, Count = g.Count }));
		}

		private static List<ActivityCountDto> ByCount(IEnumerable<ActivityCountDto> counts) =>
			counts.OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

		private static IQueryable<Activity> InPeriod(IQueryable<Activity> activities, long? from, long? to)
		{
			if (from is long f) { var start = FromUnix(f); activities = activities.Where(a => a.StartAt >= start); }
			if (to is long t) { var end = FromUnix(t); activities = activities.Where(a => a.StartAt < end); }
			return activities;
		}

		/// <summary>The one filter of the table, the figures and the export.</summary>
		private IQueryable<Activity> Filtered(int ownerCompanyId, int userId, ActivityFilterQuery query, Facet without = Facet.None)
		{
			var activities = InPeriod(VisibleActivities(ownerCompanyId, userId).AsNoTracking(), query.From, query.To);
			var types = query.Types;
			var creators = query.Creators;
			var companyIds = query.Companies;
			var priorities = query.Priorities;
			var statuses = query.Statuses;
			if (without != Facet.Types && types.Count > 0) activities = activities.Where(a => types.Contains(a.TypeId));
			if (without != Facet.Creators && creators.Count > 0) activities = activities.Where(a => a.CreatedByUserId != null && creators.Contains((int)a.CreatedByUserId));
			if (without != Facet.Companies && companyIds.Count > 0) activities = activities.Where(a => a.CompanyId != null && companyIds.Contains(a.CompanyId.Value));
			if (without != Facet.Priorities && priorities.Count > 0) activities = activities.Where(a => priorities.Contains(a.PriorityId));
			if (statuses.Count > 0) activities = activities.Where(a => statuses.Contains(a.StatusId));

			var text = query.Search?.Trim();
			if (!string.IsNullOrEmpty(text))
			{
				var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				var companies = mRepository.GetQueryable<Company>();
				var names = PersonNames();
				// Some columns have a case-insensitive collation, which ILIKE refuses: they are compared with the default one.
				activities = activities.Where(a =>
					EF.Functions.ILike(EF.Functions.Collate(a.Subject, "default"), like, "\\")
					|| (a.Notes != null && EF.Functions.ILike(EF.Functions.Collate(a.Notes, "default"), like, "\\"))
					|| companies.Any(c => c.Id == a.CompanyId && EF.Functions.ILike(EF.Functions.Collate(c.Name, "default"), like, "\\"))
					|| names.Any(n => (n.Id == a.ContactUserId || n.Id == a.CreatedByUserId) && EF.Functions.ILike(EF.Functions.Collate(n.Name!, "default"), like, "\\")));
			}
			return activities;
		}

		/// <summary>The display names of users as a query, by the rule of <c>UserNamesAsync</c>.</summary>
		private IQueryable<PersonName> PersonNames()
		{
			var infos = mRepository.GetQueryable<UserInfo>();
			return from u in mRepository.GetQueryable<User>()
				   from i in infos.Where(i => i.UserId == u.Id).DefaultIfEmpty()
				   select new PersonName
				   {
					   Id = u.Id,
					   Name = ((i.FirstName ?? "") + " " + (i.LastName ?? "")).Trim() != "" ? ((i.FirstName ?? "") + " " + (i.LastName ?? "")).Trim()
						   : (u.DisplayName ?? "").Trim() != "" ? u.DisplayName
						   : ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim() != "" ? ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim()
						   : u.UserName,
				   };
		}

		private IQueryable<Activity> Sorted(IQueryable<Activity> activities, string sort, bool? descending)
		{
			var down = descending ?? sort == "date";
			IOrderedQueryable<Activity> By<TKey>(System.Linq.Expressions.Expression<Func<Activity, TKey>> key) => down ? activities.OrderByDescending(key) : activities.OrderBy(key);

			var companies = mRepository.GetQueryable<Company>();
			var types = mRepository.GetQueryable<ActivityType>();
			var statuses = mRepository.GetQueryable<ActivityStatus>();
			var names = PersonNames();
			var ordered = sort switch
			{
				"type" => By(a => types.Where(t => t.Id == a.TypeId).Select(t => t.Name).FirstOrDefault()),
				"subject" => By(a => a.Subject),
				"company" => By(a => companies.Where(c => c.Id == a.CompanyId).Select(c => c.Name).FirstOrDefault()),
				"contact" => By(a => names.Where(n => n.Id == a.ContactUserId).Select(n => n.Name).FirstOrDefault()),
				"creator" => By(a => names.Where(n => n.Id == a.CreatedByUserId).Select(n => n.Name).FirstOrDefault()),
				// The ids run Low, Normal, High.
				"priority" => By(a => a.PriorityId),
				"status" => By(a => statuses.Where(s => s.Id == a.StatusId).Select(s => s.Name).FirstOrDefault()),
				_ => By(a => a.StartAt),
			};
			// The same rows never move between pages: the time, then the id, end every order.
			return down ? ordered.ThenByDescending(a => a.StartAt).ThenByDescending(a => a.Id) : ordered.ThenBy(a => a.StartAt).ThenBy(a => a.Id);
		}
	}
}
