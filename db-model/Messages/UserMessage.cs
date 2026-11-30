
namespace db_model.Messages
{
    public class UserMessage
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public DateTime Date { get; set; }
        public int? ToUserId { get; set; }
        public int? CompanyId { get; set; }
        public string Message { get; set; } = default!;
        /// <summary>The headline shown in lists; null for older messages (the text is shown instead).</summary>
        public string? Subject { get; set; }
        /// <summary>A UserMessageCategory id; null when not set.</summary>
        public short? CategoryId { get; set; }
        /// <summary>A UserMessagePriority id; null when not set (shown as normal).</summary>
        public short? PriorityId { get; set; }
        /// <summary>The user group the message was sent to (the recipients are then the group's members, one UserMessage2User each).</summary>
        public int? ToUserGroupId { get; set; }
        public short StatusId { get; set; }
        public DateTime LatestUpdate { get; set; }

        public List<UserMessage2User> UserMessage2Users { get; set; } = default!;
    }
}
