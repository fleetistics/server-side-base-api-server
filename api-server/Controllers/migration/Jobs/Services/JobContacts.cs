using api_server.Training;
using db_model.Companies;
using db_model.Companies.refs;
using db_model.Contacts;
using db_model.Jobs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Jobs
{
	/// <summary>A person who can be chosen as a contact, with the company their link puts them in.</summary>
	public sealed record JobContact(int UserId, string Name, int? CompanyId, string? CompanyName);

	/// <summary>
	/// Who the user may choose and see as a contact: a person of a contact link of the own company that is shared or private to the user,
	/// or an active member of the own company. The same visibility as in Contacts.
	/// </summary>
	public static class JobContacts
	{
		private const int Options = 20;

		private static IQueryable<CompanyUserContact> Links(IRepository repository, int companyId, int userId) =>
			repository.GetQueryable<CompanyUserContact>(l => l.OwnerCompanyId == companyId && (l.OwnerUserId == null || l.OwnerUserId == userId)).AsNoTracking();

		private static IQueryable<User2Company> Members(IRepository repository, int companyId) =>
			repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking();

		private static IQueryable<User> Choosable(IRepository repository, int companyId, int userId)
		{
			var linked = Links(repository, companyId, userId).Select(l => l.ContactUserId);
			var members = Members(repository, companyId).Select(m => m.UserId);
			return repository.GetQueryable<User>(u => u.StatusId == UserStatus.Active && (linked.Contains(u.Id) || members.Contains(u.Id))).AsNoTracking();
		}

		private static async Task<List<JobContact>> WithCompaniesAsync(IRepository repository, int companyId, int userId, IReadOnlyList<(int Id, string Name)> people,
			CancellationToken cancellationToken)
		{
			var ids = people.Select(p => p.Id).ToList();
			var links = await Links(repository, companyId, userId).Where(l => ids.Contains(l.ContactUserId)).ToListAsync(cancellationToken);
			// Without a link the person is a member, whose company is the own one.
			var companyOf = ids.ToDictionary(id => id, id =>
			{
				var link = links.Where(l => l.ContactUserId == id).OrderBy(l => l.OwnerUserId == null ? 0 : 1).FirstOrDefault();
				return link == null ? companyId : link.ContactCompanyId == CompanyConsts.PublicCompanyId ? null : link.ContactCompanyId;
			});
			var companyIds = companyOf.Values.Where(v => v != null).Select(v => v!.Value).Distinct().ToList();
			var names = await repository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			return people.Select(p => new JobContact(p.Id, p.Name, companyOf[p.Id], companyOf[p.Id] is int id ? names.GetValueOrDefault(id) : null)).ToList();
		}

		private static string NameOf(string? displayName, string? firstName, string? lastName, string? email)
		{
			var name = TrainingMembers.NameOf(displayName, firstName, lastName);
			return name.Length > 0 ? name : email ?? "Unnamed";
		}

		public static async Task<List<JobContact>> SearchAsync(IRepository repository, int companyId, int userId, string? search, short? kind, CancellationToken cancellationToken)
		{
			var users = Choosable(repository, companyId, userId);
			// Filtered here, so that the limit of rows applies to the people of the asked kind. Without a link a person is a member.
			var linked = Links(repository, companyId, userId).Select(l => l.ContactUserId);
			var own = Links(repository, companyId, userId).Where(l => l.ContactCompanyId == companyId).Select(l => l.ContactUserId);
			if (kind == JobKind.CompanyTask) users = users.Where(u => own.Contains(u.Id) || !linked.Contains(u.Id));
			else if (kind == JobKind.Customer) users = users.Where(u => linked.Contains(u.Id) && !own.Contains(u.Id));
			if (JobText.Clean(search) is { } text)
			{
				var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				var inCompanies = from l in Links(repository, companyId, userId)
								  join c in repository.GetQueryable<Company>().AsNoTracking() on l.ContactCompanyId equals (int?)c.Id
								  where EF.Functions.ILike(EF.Functions.Collate(c.Name, "default"), like)
								  select l.ContactUserId;
				users = users.Where(u => EF.Functions.ILike(EF.Functions.Collate(u.DisplayName!, "default"), like)
					|| EF.Functions.ILike(EF.Functions.Collate(u.FirstName + " " + u.LastName, "default"), like)
					|| EF.Functions.ILike(EF.Functions.Collate(u.Email!, "default"), like)
					|| inCompanies.Contains(u.Id));
			}
			var rows = await users.OrderBy(u => u.FirstName).ThenBy(u => u.LastName).ThenBy(u => u.Id).Take(Options)
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email }).ToListAsync(cancellationToken);
			return await WithCompaniesAsync(repository, companyId, userId, rows.Select(r => (r.Id, NameOf(r.DisplayName, r.FirstName, r.LastName, r.Email))).ToList(), cancellationToken);
		}

		/// <summary>The person when the user may choose them, else null.</summary>
		public static async Task<JobContact?> FindAsync(IRepository repository, int companyId, int userId, int contactUserId, CancellationToken cancellationToken)
		{
			var row = await Choosable(repository, companyId, userId).Where(u => u.Id == contactUserId)
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email }).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return null;
			return (await WithCompaniesAsync(repository, companyId, userId, [(row.Id, NameOf(row.DisplayName, row.FirstName, row.LastName, row.Email))], cancellationToken))[0];
		}

		/// <summary>Phone and email as they are now, when the user may see the contact.</summary>
		public static async Task<(string? Phone, string? Email)> ReachAsync(IRepository repository, int companyId, int userId, int contactUserId, CancellationToken cancellationToken)
		{
			var visible = await Links(repository, companyId, userId).AnyAsync(l => l.ContactUserId == contactUserId, cancellationToken)
				|| await Members(repository, companyId).AnyAsync(m => m.UserId == contactUserId, cancellationToken);
			if (!visible) return (null, null);
			var user = await repository.GetQueryable<User>(u => u.Id == contactUserId).AsNoTracking().Select(u => new { u.Phone, u.Email }).SingleOrDefaultAsync(cancellationToken);
			return (user?.Phone, user?.Email);
		}

		public static async Task<Dictionary<int, string>> NamesAsync(IRepository repository, IEnumerable<int> userIds, CancellationToken cancellationToken)
		{
			var ids = userIds.Distinct().ToList();
			var users = await repository.GetQueryable<User>(u => ids.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email }).ToListAsync(cancellationToken);
			return users.ToDictionary(u => u.Id, u => NameOf(u.DisplayName, u.FirstName, u.LastName, u.Email));
		}
	}
}
