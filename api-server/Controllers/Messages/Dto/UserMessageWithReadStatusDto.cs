

using System.Diagnostics.CodeAnalysis;
using db_model.Messages;

namespace api_server.Messages
{
    public class UserMessageWithReadStatusDto
    {
        public UserMessageWithReadStatusDto() { }

        //public UserMessageWithReadStatusDto(UserMessage userMessage)
        //{
        //    Id = userMessage.Id;
        //    CompanyId = userMessage.CompanyId;
        //    UserId = userMessage.UserId;
        //    Date = userMessage.Date;
        //    ToUserId = userMessage.ToUserId;
        //    Message = userMessage.Message;
        //    Subject = userMessage.Subject;
        //    CategoryId = userMessage.CategoryId;
        //    PriorityId = userMessage.PriorityId;
        //    UserReadStatusId = UserMessage2UserStatus.Unread;
        //    IsStarred = false;
        //}
        [SetsRequiredMembers]
        public UserMessageWithReadStatusDto(UserMessage userMessage, UserMessage2User? userMessage2User)
        {
            Id = userMessage.Id;
            CompanyId = userMessage.CompanyId;
            UserId = userMessage.UserId;
            Date = userMessage.Date;
            ToUserId = userMessage.ToUserId;
            Message = userMessage.Message;
            Subject = userMessage.Subject;
            CategoryId = userMessage.CategoryId;
            PriorityId = userMessage.PriorityId;
            if (userMessage2User == null)
            {
                UserReadStatusId = UserMessage2UserStatus.Unread;
                IsStarred = false;
                
            }
            else
            {
                UserReadStatusId = userMessage2User.StatusId;
                IsStarred = userMessage2User.IsStarred;
            }
        }
        public required int Id { get; set; }
        public int? CompanyId { get; set; }
        public required int UserId { get; set; }
        public required DateTime Date { get; set; }
        public int? ToUserId { get; set; }
        public required string Message { get; set; }
        public string? Subject { get; set; }
        /// <summary>A UserMessageCategory id.</summary>
        public short? CategoryId { get; set; }
        /// <summary>A UserMessagePriority id: 1 Low, 2 Normal, 3 High.</summary>
        public short? PriorityId { get; set; }
        public required short UserReadStatusId { get; set; }
        public required bool IsStarred { get; set; }
    }
}
