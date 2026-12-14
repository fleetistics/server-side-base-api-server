using api_server.Controllers.Contacts.Services;
using api_server.Services;
using api_server.Services.Notifications;
using db_model.Companies;
using db_model.Messages;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Templates;
using Microsoft.EntityFrameworkCore;

namespace api_server.Messages
{
	/// <summary>What a send made: the message and who it reached.</summary>
	public sealed record SentUserMessage(int MessageId, string Subject, int RecipientCount);

	/// <summary>
	/// Messages between people of the caller's company and the contacts it keeps: sent from the Messaging page or from a contact's Message button.
	/// A message is one UserMessage with a UserMessage2User row for each recipient, and one for the sender, so everybody can star and archive it.
	/// Every recipient with an email address is emailed (a contact, who never signs in, must have one); colleagues also read it in the app.
	/// </summary>
	public interface IUserMessagesService
	{
		Task<UserMessageLookupsDto> GetLookupsAsync(CancellationToken cancellationToken);
		/// <summary>The caller's messages (received and sent), newest first, at most 500.</summary>
		Task<IReadOnlyList<UserMessageRowDto>> ListAsync(int userId, CancellationToken cancellationToken);
		Task<IReadOnlyList<MessageRecipientDto>> FindRecipientsAsync(int companyId, int userId, string? query, CancellationToken cancellationToken);
		/// <param name="emailEveryone">True: every recipient with an address is emailed. False: only contacts are (they have no other way to read it).</param>
		/// <param name="save">False: nothing is saved here; the caller saves (together with something else that must stand or fall with the message).</param>
		/// <param name="toAllEmployees">
		/// Step 10 (company broadcast): true sends the message to every active colleague of the company except the sender, and the request must name no one else
		/// (no person, group or address). Only the company broadcast uses it; <c>SendUserMessageDto</c> has no such field, so <c>POST /api/messages</c> cannot reach it.
		/// </param>
		Task<ContactResult<SentUserMessage>> SendAsync(int companyId, int userId, SendUserMessageDto request, bool emailEveryone, bool save, CancellationToken cancellationToken, bool toAllEmployees = false);
		/// <summary>Step 10: how many people <c>SendAsync(..., toAllEmployees: true)</c> would reach (the same query as the send, so the two cannot drift).</summary>
		Task<int> CountEmployeeRecipientsAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<ContactResult<UserMessageRowDto>> GetAsync(int userId, int messageId, CancellationToken cancellationToken);
		Task<ContactResult<UserMessageRowDto>> PatchAsync(int userId, int messageId, PatchUserMessageDto request, CancellationToken cancellationToken);
	}

	public sealed class UserMessagesService : IUserMessagesService
	{
		private const int MaxRows = 500;
		private const int MaxRecipients = 20;

		public UserMessagesService(IRepository repository, IContactsService contacts, INotificationSender sender, TimeProvider time, ILogger<UserMessagesService> logger)
		{
			mRepository = repository;
			mContacts = contacts;
			mSender = sender;
			mTime = time;
			mLogger = logger;
		}

		public async Task<UserMessageLookupsDto> GetLookupsAsync(CancellationToken cancellationToken) => new()
		{
			Categories = (await mRepository.GetQueryable<UserMessageCategory>().AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken)).Select(c => new MessageLookupItemDto { Id = c.Id, Name = c.Name }).ToList(),
			Priorities = (await mRepository.GetQueryable<UserMessagePriority>().AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken)).Select(c => new MessageLookupItemDto { Id = c.Id, Name = c.Name }).ToList(),
		};

		// ---- read ----

		public async Task<IReadOnlyList<UserMessageRowDto>> ListAsync(int userId, CancellationToken cancellationToken)
		{
			var rows = await mRepository.GetQueryable<UserMessage2User>(r => r.UserId == userId).AsNoTracking()
				.Join(mRepository.GetQueryable<UserMessage>().AsNoTracking(), r => r.UserMessageId, m => m.Id, (r, m) => new { r.StatusId, r.IsStarred, Message = m })
				.OrderByDescending(x => x.Message.Date).ThenByDescending(x => x.Message.Id).Take(MaxRows)
				.ToListAsync(cancellationToken);
			return await ToRowsAsync(userId, rows.Select(x => (x.Message, x.StatusId, x.IsStarred)).ToList(), cancellationToken);
		}

		public async Task<ContactResult<UserMessageRowDto>> GetAsync(int userId, int messageId, CancellationToken cancellationToken)
		{
			var row = await mRepository.GetQueryable<UserMessage2User>(r => r.UserId == userId && r.UserMessageId == messageId).AsNoTracking()
				.Join(mRepository.GetQueryable<UserMessage>().AsNoTracking(), r => r.UserMessageId, m => m.Id, (r, m) => new { r.StatusId, r.IsStarred, Message = m })
				.SingleOrDefaultAsync(cancellationToken);
			if (row == null) return ContactResult<UserMessageRowDto>.NotFound("There is no such message.");
			return ContactResult<UserMessageRowDto>.Ok((await ToRowsAsync(userId, new() { (row.Message, row.StatusId, row.IsStarred) }, cancellationToken))[0]);
		}

		private async Task<List<UserMessageRowDto>> ToRowsAsync(int userId, List<(UserMessage Message, short StatusId, bool IsStarred)> items, CancellationToken cancellationToken)
		{
			var userIds = items.SelectMany(i => new[] { (int?)i.Message.UserId, i.Message.ToUserId }).Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
			var users = (await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email }).ToListAsync(cancellationToken))
				.ToDictionary(u => u.Id, u => (Name: Pick(u.DisplayName, UserNameHelper.Compose(u.FirstName, u.LastName), u.UserName), Email: u.Email));
			var groupIds = items.Select(i => i.Message.ToUserGroupId).Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
			var groups = groupIds.Count == 0 ? new Dictionary<int, string>()
				: await mRepository.GetQueryable<UserGroup>(g => groupIds.Contains(g.Id)).AsNoTracking().ToDictionaryAsync(g => g.Id, g => g.Name, cancellationToken);

			return items.Select(i =>
			{
				var m = i.Message;
				string? toName = null;
				if (m.ToUserGroupId is int gid) toName = groups.TryGetValue(gid, out var gn) ? gn : "Group";
				else if (m.ToUserId is int uid && users.TryGetValue(uid, out var to)) toName = to.Name;
				// Step 10: a message with no person and no group is a company-wide one (a broadcast, or a mission message to the whole company).
				else if (m.ToUserId == null) toName = "All employees";
				var known = users.TryGetValue(m.UserId, out var from);
				return new UserMessageRowDto
				{
					Id = m.Id,
					SenderUserId = m.UserId,
					SenderName = known ? from.Name : "Unknown user",
					SenderEmail = known ? from.Email : null,
					ToName = toName,
					Subject = m.Subject,
					Message = m.Message,
					CategoryId = m.CategoryId,
					PriorityId = m.PriorityId,
					Date = m.Date,
					StatusId = i.StatusId,
					IsStarred = i.IsStarred,
					IsSent = m.UserId == userId,
				};
			}).ToList();
		}

		public async Task<IReadOnlyList<MessageRecipientDto>> FindRecipientsAsync(int companyId, int userId, string? query, CancellationToken cancellationToken)
		{
			var q = (query ?? "").Trim();
			bool Matches(params string?[] values) => q.Length == 0 || values.Any(v => v != null && v.Contains(q, StringComparison.CurrentCultureIgnoreCase));

			var groups = (await mRepository.GetQueryable<UserGroup>(g => g.CompanyId == companyId).AsNoTracking().OrderBy(g => g.Name).ToListAsync(cancellationToken))
				.Where(g => Matches(g.Name)).Take(MaxRecipients).ToList();
			var groupIds = groups.Select(g => g.Id).ToList();
			var sizes = groupIds.Count == 0 ? new Dictionary<int, int>()
				: (await mRepository.GetQueryable<User2Group>(m => groupIds.Contains(m.GroupId)).AsNoTracking().GroupBy(m => m.GroupId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken)).ToDictionary(x => x.Key, x => x.Count);

			var people = (await mContacts.ListPeopleAsync(companyId, userId, cancellationToken))
				.Where(p => p.Id != userId && p.StatusId == UserStatus.Active && Matches(p.Name, p.Email))
				.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Take(MaxRecipients).ToList();

			return groups.Select(g => new MessageRecipientDto { Type = "group", Id = g.Id, Name = g.Name, Detail = $"{sizes.GetValueOrDefault(g.Id)} members" })
				.Concat(people.Select(p => new MessageRecipientDto { Type = "person", Id = p.Id, Name = p.Name, Email = p.Email, Detail = p.IsEmployee ? "Colleague" : "Contact" }))
				.ToList();
		}

		// ---- send ----

		public async Task<ContactResult<SentUserMessage>> SendAsync(int companyId, int userId, SendUserMessageDto request, bool emailEveryone, bool save, CancellationToken cancellationToken, bool toAllEmployees = false)
		{
			var text = (request.Message ?? "").Trim();
			if (text.Length == 0) return ContactResult<SentUserMessage>.Invalid("Write the message first.");
			// Step 10: a broadcast names nobody; every other send is checked exactly as before.
			if (toAllEmployees)
			{
				if (request.ToUserId != null || request.ToUserGroupId != null || !string.IsNullOrWhiteSpace(request.ToEmail))
					return ContactResult<SentUserMessage>.Invalid("A broadcast has no single recipient.");
			}
			else if ((request.ToUserId != null ? 1 : 0) + (request.ToUserGroupId != null ? 1 : 0) + (!string.IsNullOrWhiteSpace(request.ToEmail) ? 1 : 0) != 1)
				return ContactResult<SentUserMessage>.Invalid("Choose who to send it to: a person, a group or an email address.");
			if (request.CategoryId is short cid && !await mRepository.GetQueryable<UserMessageCategory>(c => c.Id == cid).AnyAsync(cancellationToken)) return ContactResult<SentUserMessage>.Invalid("Unknown category.");
			if (request.PriorityId is short pid && !await mRepository.GetQueryable<UserMessagePriority>(p => p.Id == pid).AnyAsync(cancellationToken)) return ContactResult<SentUserMessage>.Invalid("Unknown priority.");

			var resolved = await ResolveRecipientsAsync(companyId, userId, request, toAllEmployees, cancellationToken);
			if (resolved.Error != null) return ContactResult<SentUserMessage>.Invalid(resolved.Error);
			var recipients = resolved.People;

			var sender = await mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking()
				.Select(u => new { u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email }).SingleOrDefaultAsync(cancellationToken);
			if (sender == null) return ContactResult<SentUserMessage>.NotFound("There is no such user.");
			var senderName = Pick(sender.DisplayName, UserNameHelper.Compose(sender.FirstName, sender.LastName), sender.UserName);
			var companyName = await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);

			var subject = SingleLine(request.Subject);
			var emailSubject = subject.Length == 0 ? $"Message from {senderName}" : subject;
			string? priority = request.PriorityId == UserMessagePriority.High ? MessagePriorities.High : request.PriorityId == UserMessagePriority.Low ? MessagePriorities.Low : null;

			// Emails are written into the repository, not saved yet: they are saved with the message.
			foreach (var person in recipients)
			{
				var isContact = person.KindId == UserKind.Contact;
				if (!emailEveryone && !isContact) continue;
				if (string.IsNullOrWhiteSpace(person.Email))
				{
					// A colleague without an address still gets it in the app; a contact has no other way to read it.
					if (!isContact) continue;
					return ContactResult<SentUserMessage>.Invalid(recipients.Count == 1 ? "This contact has no email address." : person.Name + " has no email address.");
				}
				var error = await QueueEmailAsync(person, senderName, sender.Email, companyName, emailSubject, text, priority, userId, cancellationToken);
				if (error != null) return ContactResult<SentUserMessage>.Invalid(error);
			}

			var now = mTime.GetUtcNow().UtcDateTime;
			var message = new UserMessage
			{
				UserId = userId,
				Date = now,
				// Step 10: a broadcast has neither a person nor a group (the same marker the mission feed uses for a company-wide message).
				ToUserId = request.ToUserGroupId == null && !toAllEmployees ? recipients[0].Id : null,
				ToUserGroupId = request.ToUserGroupId,
				CompanyId = companyId,
				Message = text,
				Subject = subject.Length == 0 ? null : subject,
				CategoryId = request.CategoryId,
				PriorityId = request.PriorityId,
				StatusId = UserMessageStatus.Active,
				LatestUpdate = now,
				UserMessage2Users = new List<UserMessage2User> { new() { UserId = userId, StatusId = UserMessage2UserStatus.Read, LatestUpdate = now } },
			};
			foreach (var r in recipients) message.UserMessage2Users.Add(new UserMessage2User { UserId = r.Id, StatusId = UserMessage2UserStatus.Unread, LatestUpdate = now });
			mRepository.Create(message);
			if (save) await mRepository.SaveAsync(cancellationToken);
			return ContactResult<SentUserMessage>.Ok(new SentUserMessage(message.Id, emailSubject, recipients.Count));
		}

		private sealed record Recipient(int Id, string Name, string? Email, short KindId);

		/// <summary>
		/// Step 10: the users a company broadcast reaches, as a query of <see cref="User"/> rows. The group send's rule for "active members" (a membership row of the company with
		/// status Active or WithOtherCompany, see ContactsService.MemberStatusesAsync) applied to every member, minus the sender, minus contacts (a contact never signs in and could be
		/// emailed). Like the group send it keeps Test-kind users and does not read User.StatusId. user2company has one row per user and company, so there are no duplicates.
		/// </summary>
		private IQueryable<User> EmployeeRecipients(int companyId, int userId) =>
			mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId != userId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany))
				.AsNoTracking()
				.Join(mRepository.GetQueryable<User>(u => u.KindId != UserKind.Contact).AsNoTracking(), m => m.UserId, u => u.Id, (m, u) => u);

		public Task<int> CountEmployeeRecipientsAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			EmployeeRecipients(companyId, userId).CountAsync(cancellationToken);

		private async Task<(List<Recipient> People, string? Error)> ResolveRecipientsAsync(int companyId, int userId, SendUserMessageDto request, bool toAllEmployees, CancellationToken cancellationToken)
		{
			if (toAllEmployees)
			{
				var colleagues = await EmployeeRecipients(companyId, userId).OrderBy(u => u.Id)
					.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.UserName, u.Email, u.KindId }).ToListAsync(cancellationToken);
				if (colleagues.Count == 0) return (new(), "There is no one else in your company to send it to.");
				return (colleagues.Select(u => new Recipient(u.Id, Pick(u.DisplayName, UserNameHelper.Compose(u.FirstName, u.LastName), u.UserName), u.Email, u.KindId)).ToList(), null);
			}
			if (request.ToUserId is int toId)
			{
				if (toId == userId) return (new(), "You cannot send a message to yourself.");
				// Visibility is the contact rule: another user's private contact is "not found".
				var person = await mContacts.GetPersonAsync(companyId, userId, toId, cancellationToken);
				if (person.Outcome != ContactOutcome.Done) return (new(), "There is no such person.");
				var p = person.Value!;
				if (p.StatusId == UserStatus.Archived) return (new(), "An archived person cannot be messaged.");
				if (p.StatusId != UserStatus.Active) return (new(), p.Name + " is suspended and cannot be messaged.");
				return (new() { new Recipient(p.Id, p.Name, p.Email, p.KindId) }, null);
			}
			if (request.ToUserGroupId is int groupId)
			{
				var group = await mRepository.GetQueryable<UserGroup>(g => g.Id == groupId && g.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
				if (group == null) return (new(), "There is no such group.");
				var memberIds = await mRepository.GetQueryable<User2Group>(m => m.GroupId == groupId && m.CompanyId == companyId && m.UserId != userId).AsNoTracking().Select(m => m.UserId).ToListAsync(cancellationToken);
				var people = (await mContacts.ListPeopleAsync(companyId, userId, cancellationToken)).Where(p => memberIds.Contains(p.Id) && p.StatusId == UserStatus.Active).ToList();
				if (people.Count == 0) return (new(), "There is no one else in " + group.Name + " to send it to.");
				return (people.Select(p => new Recipient(p.Id, p.Name, p.Email, p.KindId)).ToList(), null);
			}
			var email = request.ToEmail!.Trim();
			var match = (await mContacts.ListPeopleAsync(companyId, userId, cancellationToken))
				.FirstOrDefault(p => p.Id != userId && p.StatusId == UserStatus.Active && string.Equals(p.Email?.Trim(), email, StringComparison.OrdinalIgnoreCase));
			if (match == null) return (new(), "No user or contact has this address.");
			return (new() { new Recipient(match.Id, match.Name, match.Email, match.KindId) }, null);
		}

		/// <summary>Writes the email into the repository (not saved). Null when it is queued, otherwise why it could not be.</summary>
		private async Task<string?> QueueEmailAsync(Recipient to, string senderName, string? senderEmail, string companyName, string subject, string body, string? priority, int senderId, CancellationToken cancellationToken)
		{
			var data = new ContactMessageData
			{
				RecipientName = FirstWord(to.Name),
				SenderName = senderName,
				SenderCompanyName = companyName,
				Subject = subject,
				Body = body,
			};
			var envelope = new EmailEnvelope
			{
				To = to.Email!.Trim(),
				ToName = SingleLineOrNull(to.Name),
				ReplyTo = string.IsNullOrWhiteSpace(senderEmail) ? null : senderEmail.Trim(),
				ReplyToName = string.IsNullOrWhiteSpace(senderEmail) ? null : SingleLineOrNull(senderName),
				Priority = priority,
				Ref = $"contact-message-{to.Id}-{senderId}",
			};
			try
			{
				await mSender.CreateEmailFromTemplateAsync(mRepository, envelope, data, null, cancellationToken);
				return null;
			}
			catch (TemplateNotFoundException)
			{
				return "The message template is missing: add 'contact-message' on Portal Admin > Message templates.";
			}
			catch (InvalidOperationException)
			{
				return "Email sending is not available right now.";
			}
			catch (Exception ex) when (ex is ArgumentException or TemplateRenderException or TemplateModelException)
			{
				// Neither the address nor the text goes to the log.
				mLogger.LogWarning(ex, "A message to user {RecipientId} could not be turned into an email", to.Id);
				return "The message could not be turned into an email. Check the address and the text.";
			}
		}

		// ---- the caller's own state ----

		public async Task<ContactResult<UserMessageRowDto>> PatchAsync(int userId, int messageId, PatchUserMessageDto request, CancellationToken cancellationToken)
		{
			var row = await mRepository.GetQueryable<UserMessage2User>(r => r.UserId == userId && r.UserMessageId == messageId).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return ContactResult<UserMessageRowDto>.NotFound("There is no such message.");

			if (request.IsStarred != null) row.IsStarred = request.IsStarred.Value;
			if (request.IsArchived == true) row.StatusId = UserMessage2UserStatus.Archived;
			else if (request.IsArchived == false && row.StatusId == UserMessage2UserStatus.Archived) row.StatusId = UserMessage2UserStatus.Read;
			if (request.IsRead == true && row.StatusId == UserMessage2UserStatus.Unread) row.StatusId = UserMessage2UserStatus.Read;
			else if (request.IsRead == false && row.StatusId == UserMessage2UserStatus.Read) row.StatusId = UserMessage2UserStatus.Unread;
			row.LatestUpdate = mTime.GetUtcNow().UtcDateTime;
			await mRepository.SaveAsync(cancellationToken);
			return await GetAsync(userId, messageId, cancellationToken);
		}

		private static string SingleLine(string? value) => string.Join(' ', (value ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

		private static string? SingleLineOrNull(string? value) { var s = SingleLine(value); return s.Length == 0 ? null : s; }

		private static string FirstWord(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

		private static string Pick(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

		private readonly IRepository mRepository;
		private readonly IContactsService mContacts;
		private readonly INotificationSender mSender;
		private readonly TimeProvider mTime;
		private readonly ILogger<UserMessagesService> mLogger;
	}
}
