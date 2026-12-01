using db_model.Companies;
using db_model.Messages;
using exs.Commons;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Messages
{
	public interface IMissionMessageService
	{
		Task<UserMessageWithReadStatusDto> SendMessageAsync(int userId, int? companyId, SendMessageRequestData body, CancellationToken cancellationToken);

		/// <summary>Marks the message as read by the user. False when the message doesn't exist or isn't visible to the user.</summary>
		Task<bool> SetMessageReadStatusAsync(int userId, int? companyId, int messageId, CancellationToken cancellationToken);
	}

	public sealed class MissionMessageService : IMissionMessageService
	{
		public MissionMessageService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<UserMessageWithReadStatusDto> SendMessageAsync(int userId, int? companyId, SendMessageRequestData body, CancellationToken cancellationToken)
		{
			if (companyId == null) throw new TUserMessageException("No active company.");
			if (string.IsNullOrWhiteSpace(body.Message)) throw new TUserMessageException("Message is required.");

			//if (body.ToUserId != null)
			//{
			//	var toUserId = body.ToUserId.Value;
			//	var isMember = await mRepository.GetQueryable<User2Company>(u =>
			//			u.CompanyId == companyId && u.UserId == toUserId
			//			&& (u.StatusId == User2CompanyStatus.Active || u.StatusId == User2CompanyStatus.WithOtherCompany))
			//		.AnyAsync(cancellationToken);
			//	if (!isMember) throw new TUserMessageException("Recipient is not a member of the company.");
			//}

			var now = DateTime.UtcNow;
			var entity = new UserMessage
			{
				UserId = userId,
				CompanyId = companyId,
				ToUserId = body.ToUserId,
				Date = now,
				Message = body.Message,
                CategoryId = UserMessageCategory.MissionMessage,
                StatusId = UserMessageStatus.Active,
				LatestUpdate = now
			};
			mRepository.Create(entity);
			await mRepository.SaveAsync(cancellationToken);

			return new UserMessageWithReadStatusDto(entity);
		}

		public async Task<bool> SetMessageReadStatusAsync(int userId, int? companyId, int messageId, CancellationToken cancellationToken)
		{
			if (companyId == null) throw new TUserMessageException("No active company.");

			// Same visibility rule as the mission context feed: company broadcast, addressed to the user, or sent by them.
			var visible = await mRepository.GetQueryable<UserMessage>(m =>
					m.Id == messageId
					&& m.CompanyId == companyId
					&& m.StatusId == UserMessageStatus.Active
					&& (m.ToUserId == null || m.ToUserId == userId || m.UserId == userId))
				.AnyAsync(cancellationToken);
			if (!visible) return false;

			var now = DateTime.UtcNow;
			var link = await mRepository.GetQueryable<UserMessage2User>(r => r.UserMessageId == messageId && r.UserId == userId)
				.FirstOrDefaultAsync(cancellationToken);
			if (link == null)
			{
				mRepository.Create(new UserMessage2User
				{
					UserMessageId = messageId,
					UserId = userId,
					StatusId = UserMessage2UserStatus.Read,
					LatestUpdate = now
				});
			}
			else if (link.StatusId != UserMessage2UserStatus.Read)
			{
				link.StatusId = UserMessage2UserStatus.Read;
				link.LatestUpdate = now;
			}
			else
			{
				return true; // already read - keep LatestUpdate so the delta feed doesn't resend it
			}

			await mRepository.SaveAsync(cancellationToken);
			return true;
		}

		private readonly IRepository mRepository;
	}
}
