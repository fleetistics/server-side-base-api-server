using db_model.Contacts;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.BillingManagement
{
	public static class PersonNames
	{
		/// <summary>
		/// The names of people as another company may read them: no sign-in name and no email address, so a person without a name has none here and is missing from the answer.
		/// </summary>
		public static async Task<Dictionary<int, string>> ReadAsync(IRepository repository, List<int> userIds, CancellationToken cancellationToken)
		{
			if (userIds.Count == 0) return [];
			return (await (from u in repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
						   join i0 in repository.GetQueryable<UserInfo>().AsNoTracking() on u.Id equals i0.UserId into infos
						   from i in infos.DefaultIfEmpty()
						   select new { u.Id, u.DisplayName, u.FirstName, u.LastName, InfoFirst = i == null ? null : i.FirstName, InfoLast = i == null ? null : i.LastName }).ToListAsync(cancellationToken))
				.DistinctBy(u => u.Id).Select(u => new { u.Id, Name = QuoteRules.PersonName(u.InfoFirst, u.InfoLast, u.DisplayName, u.FirstName, u.LastName, null) })
				.Where(u => u.Name.Length > 0 && !u.Name.Contains('@')).ToDictionary(u => u.Id, u => u.Name);
		}
	}
}
