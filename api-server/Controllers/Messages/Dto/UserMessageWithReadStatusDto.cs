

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
        }

        public int Id { get; set; }
        public int? CompanyId { get; set; }
        public int UserId { get; set; }
        public DateTime Date { get; set; }
        public int? ToUserId { get; set; }
        public string Message { get; set; } = default!;
        public short? UserReadStatusId { get; set; }
    }
}
