

using db_model.Messages;

namespace api_server.Messages
{
    public class UserMessageWithReadStatusDto
    {
        public UserMessageWithReadStatusDto() { }

        public UserMessageWithReadStatusDto(UserMessage userMessage)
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
        }

        public int Id { get; set; }
        public int? CompanyId { get; set; }
        public int UserId { get; set; }
        public DateTime Date { get; set; }
        public int? ToUserId { get; set; }
        public string Message { get; set; } = default!;
        public string? Subject { get; set; }
        /// <summary>A UserMessageCategory id.</summary>
        public short? CategoryId { get; set; }
        /// <summary>A UserMessagePriority id: 1 Low, 2 Normal, 3 High.</summary>
        public short? PriorityId { get; set; }
        public short? UserReadStatusId { get; set; }
        public bool IsStarred { get; set; }
    }
}
