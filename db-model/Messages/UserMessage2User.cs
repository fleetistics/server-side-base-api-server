

namespace db_model.Messages
{
    public class UserMessage2User
    {
        public int UserMessageId { get; set; }
        public int UserId { get; set; }
        /// <summary>A UserMessage2UserStatus id: Unread, Read or Archived.</summary>
        public short StatusId { get; set; }
        /// <summary>Marked with a star by this user (in their inbox or among what they sent).</summary>
        public bool IsStarred { get; set; }
        public DateTime LatestUpdate { get; set; }

    }
}
