using api_server.Controllers.Contacts.Dto;
using api_server.Messages;
using db_model.Contacts;

namespace api_server.Controllers.Contacts.Services
{
	/// <summary>
	/// Sends a message to a contact (or colleague) from the Message button of the contact panel: the message is kept for the Messaging page, the
	/// person gets it by email through the notification system, and a Message activity is logged for it.
	/// The caller must be able to see the person. Replies go to the caller's own address.
	/// </summary>
	public interface IContactMessagesService
	{
		Task<ContactResult<ContactMessageResultDto>> SendAsync(int ownerCompanyId, int userId, int personId, SendContactMessageDto request, CancellationToken cancellationToken);
	}

	public sealed class ContactMessagesService : IContactMessagesService
	{
		public ContactMessagesService(IContactsService contacts, IUserMessagesService messages, IActivitiesService activities, TimeProvider time)
		{
			mContacts = contacts;
			mMessages = messages;
			mActivities = activities;
			mTime = time;
		}

		public async Task<ContactResult<ContactMessageResultDto>> SendAsync(int ownerCompanyId, int userId, int personId, SendContactMessageDto request, CancellationToken cancellationToken)
		{
			// Visibility is the contact rule: another user's private contact is "not found".
			var person = await mContacts.GetPersonAsync(ownerCompanyId, userId, personId, cancellationToken);
			if (person.Outcome != ContactOutcome.Done) return ContactResult<ContactMessageResultDto>.NotFound(person.Message);
			var contact = person.Value!;

			// Everyone is emailed from here, and nothing is saved yet: the message, the queued email and the activity are saved together
			// by the activity service, so there is no message without its activity (or the other way round).
			var sent = await mMessages.SendAsync(ownerCompanyId, userId, new SendUserMessageDto
			{
				ToUserId = personId,
				Subject = request.Subject,
				Message = request.Body,
				CategoryId = request.CategoryId,
				PriorityId = request.PriorityId,
			}, emailEveryone: true, save: false, cancellationToken);
			if (sent.Outcome != ContactOutcome.Done) return ContactResult<ContactMessageResultDto>.Invalid(sent.Message ?? "The message could not be sent.");

			var activity = await mActivities.CreateAsync(ownerCompanyId, userId, new SaveActivityDto
			{
				TypeId = ActivityType.Message,
				Subject = sent.Value!.Subject,
				Notes = request.Body.Trim(),
				CompanyId = contact.CompanyId,
				ContactUserId = personId,
				StartAt = mTime.GetUtcNow().UtcDateTime,
				DurationMinutes = 5,
				Log = true,
			}, cancellationToken, allowMessage: true);
			if (activity.Outcome != ContactOutcome.Done)
			{
				// Nothing was saved: the request's scope ends without the message and the queued email.
				return ContactResult<ContactMessageResultDto>.Invalid(activity.Message ?? "The message could not be recorded.");
			}
			return ContactResult<ContactMessageResultDto>.Ok(new ContactMessageResultDto { ActivityId = activity.Value!.Id });
		}

		private readonly IContactsService mContacts;
		private readonly IUserMessagesService mMessages;
		private readonly IActivitiesService mActivities;
		private readonly TimeProvider mTime;
	}
}
