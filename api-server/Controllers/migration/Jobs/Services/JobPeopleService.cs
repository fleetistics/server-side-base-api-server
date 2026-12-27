using api_server.Training;
using db_model.Jobs;
using exs.Database.Commons.Interfaces;

namespace api_server.Jobs
{
	/// <summary>The people a request or a job can name.</summary>
	public interface IJobPeopleService
	{
		Task<List<JobContactDto>> ContactsAsync(int companyId, int userId, string? search, short? kind, CancellationToken cancellationToken);
		/// <summary>The active members of the company.</summary>
		Task<List<JobPersonDto>> PeopleAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class JobPeopleService(IRepository repository) : IJobPeopleService
	{
		public async Task<List<JobContactDto>> ContactsAsync(int companyId, int userId, string? search, short? kind, CancellationToken cancellationToken) =>
			(await JobContacts.SearchAsync(repository, companyId, userId, search, kind, cancellationToken))
				.Select(c => new JobContactDto { UserId = c.UserId, Name = c.Name, CompanyName = c.CompanyName, KindId = c.CompanyId == companyId ? JobKind.CompanyTask : JobKind.Customer })
				.ToList();

		public async Task<List<JobPersonDto>> PeopleAsync(int companyId, CancellationToken cancellationToken) =>
			(await TrainingMembers.ListAsync(repository, companyId, cancellationToken))
				.Select(m => new JobPersonDto { UserId = m.UserId, Name = m.Name }).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}
}
