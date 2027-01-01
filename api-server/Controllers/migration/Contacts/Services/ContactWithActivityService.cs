using api_server.Controllers.Contacts.Dto;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Controllers.Contacts.Services
{
	public interface IContactWithActivityService
	{
		Task<ContactResult<ContactPersonDto>> CreateAsync(int ownerCompanyId, int userId, SaveContactWithActivityDto request, CancellationToken cancellationToken);
	}

	/// <summary>A new contact and their first activity in one transaction: when either is refused, nothing is saved.</summary>
	public sealed class ContactWithActivityService(IRepository repository, IContactsService contacts, IActivitiesService activities) : IContactWithActivityService
	{
		public async Task<ContactResult<ContactPersonDto>> CreateAsync(int ownerCompanyId, int userId, SaveContactWithActivityDto request, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				// Returning without a commit rolls everything back, a new company included.
				var person = await contacts.CreatePersonAsync(ownerCompanyId, userId, request.Person, cancellationToken);
				if (person.Outcome != ContactOutcome.Done) return ContactResult<ContactPersonDto>.Invalid($"Contact: {person.Message}");

				request.Activity.ContactUserId = person.Value!.Id;
				request.Activity.CompanyId = person.Value.CompanyId;
				request.Activity.Log = false;
				var activity = await activities.CreateAsync(ownerCompanyId, userId, request.Activity, cancellationToken);
				if (activity.Outcome != ContactOutcome.Done) return ContactResult<ContactPersonDto>.Invalid($"Activity: {activity.Message}");

				await transaction.CommitAsync(cancellationToken);
				return person;
			});
		}
	}
}
