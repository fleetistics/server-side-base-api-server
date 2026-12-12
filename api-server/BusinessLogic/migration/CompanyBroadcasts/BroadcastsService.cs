using api_server.Controllers.Contacts.Services;
using api_server.Messages;
using api_server.Services;
using db_model.Companies;
using db_model.CompanyManagement;
using db_model.Messages;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyBroadcasts
{
	public enum BroadcastOutcome
	{
		Done,
		/// <summary>The caller is in the public company, or nobody else in the company would receive it. 400 <c>NoRecipients</c>.</summary>
		NoRecipients,
	}

	public sealed record BroadcastResult<T>(BroadcastOutcome Outcome, T? Value = default)
	{
		public static BroadcastResult<T> Ok(T value) => new(BroadcastOutcome.Done, value);
		public static BroadcastResult<T> Fail(BroadcastOutcome outcome) => new(outcome);
	}

	public interface IBroadcastsService
	{
		/// <summary>The newest 100 broadcasts of the company and the number of people the next one would reach. Two statements, whatever the number of rows.</summary>
		Task<BroadcastListDto> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>
		/// Sends the text to every active colleague of the company (in-app only, nobody is emailed) and logs it, in one transaction. NoRecipients for the public company or when nobody
		/// else would receive it. Any other failure is an exception (500), never NoRecipients.
		/// </summary>
		Task<BroadcastResult<BroadcastDto>> SendAsync(int companyId, int userId, BroadcastCreateDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Logic across two areas (hence a mixed area): the log row is <c>cmp_broadcast</c> (CompanyManagement) and the message and its recipient rows come from the Messages area through
	/// <see cref="IUserMessagesService"/>, whose "all employees" recipient is the only place that decides who is reached. Nothing runs outside a request.
	/// </summary>
	public sealed class BroadcastsService : IBroadcastsService
	{
		public BroadcastsService(IRepository repository, IUserMessagesService messages, TimeProvider time)
		{
			mRepository = repository;
			mMessages = messages;
			mTime = time;
		}

		public async Task<BroadcastListDto> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return new BroadcastListDto { RecipientCount = 0, Items = [] };
			// Statement 1: the newest rows joined to the sender's name (index IX_cmp_broadcast_company).
			var rows = await mRepository.GetQueryable<Broadcast>(b => b.CompanyId == companyId).AsNoTracking()
				.OrderByDescending(b => b.Id).Take(BroadcastLimits.MaxRows)
				.Join(mRepository.GetQueryable<User>().AsNoTracking(), b => b.SenderUserId, u => u.Id, (b, u) => new { Broadcast = b, u.DisplayName, u.FirstName, u.LastName, u.UserName })
				.ToListAsync(cancellationToken);
			// Statement 2: the same query the send uses.
			var count = await mMessages.CountEmployeeRecipientsAsync(companyId, userId, cancellationToken);
			return new BroadcastListDto
			{
				RecipientCount = count,
				Items = rows.Select(r => ToDto(r.Broadcast, Name(r.DisplayName, r.FirstName, r.LastName, r.UserName))).ToList(),
			};
		}

		public async Task<BroadcastResult<BroadcastDto>> SendAsync(int companyId, int userId, BroadcastCreateDto request, CancellationToken cancellationToken)
		{
			if (companyId == CompanyConsts.PublicCompanyId) return BroadcastResult<BroadcastDto>.Fail(BroadcastOutcome.NoRecipients);
			var text = request.Message!.Trim();
			var db = mRepository.DbContext;
			BroadcastDto? result = null;
			var noRecipients = false;

			// The execution strategy may run the block again, hence the cleared tracker and the reset state. The message, its recipient rows and the log row stand or fall together.
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				result = null;
				noRecipients = false;
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

				var message = new SendUserMessageDto { Message = text, CategoryId = UserMessageCategory.General };
				var sent = await mMessages.SendAsync(companyId, userId, message, emailEveryone: false, save: true, cancellationToken, toAllEmployees: true);
				if (sent.Outcome != ContactOutcome.Done)
				{
					// The only expected failure is "no one else in your company"; anything else is a bug and stays a 500.
					if (await mMessages.CountEmployeeRecipientsAsync(companyId, userId, cancellationToken) == 0) { noRecipients = true; return; }
					throw new InvalidOperationException($"The broadcast could not be sent: {sent.Outcome} {sent.Message}");
				}

				var log = new Broadcast
				{
					CompanyId = companyId,
					SenderUserId = userId,
					UserMessageId = sent.Value!.MessageId,
					Message = text,
					RecipientCount = sent.Value.RecipientCount,
					CreationDate = mTime.GetUtcNow().UtcDateTime,
				};
				mRepository.Create(log);
				await mRepository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);

				var sender = await mRepository.GetQueryable<User>(u => u.Id == userId).AsNoTracking().Select(u => new { u.DisplayName, u.FirstName, u.LastName, u.UserName }).SingleAsync(cancellationToken);
				result = ToDto(log, Name(sender.DisplayName, sender.FirstName, sender.LastName, sender.UserName));
			});

			return noRecipients ? BroadcastResult<BroadcastDto>.Fail(BroadcastOutcome.NoRecipients) : BroadcastResult<BroadcastDto>.Ok(result!);
		}

		private static BroadcastDto ToDto(Broadcast b, string senderName) => new()
		{
			Id = b.Id, Message = b.Message, SentByUserId = b.SenderUserId, SentByName = senderName, RecipientCount = b.RecipientCount, SentDate = b.CreationDate,
		};

		private static string Name(string? displayName, string? firstName, string? lastName, string? userName) =>
			new[] { displayName, UserNameHelper.Compose(firstName, lastName), userName }.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

		private readonly IRepository mRepository;
		private readonly IUserMessagesService mMessages;
		private readonly TimeProvider mTime;
	}
}
