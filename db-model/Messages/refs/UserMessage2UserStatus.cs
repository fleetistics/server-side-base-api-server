
namespace db_model.Messages
{ 
  
    public class UserMessage2UserStatus
    {
        public const short Read = 1;
        public const short Unread = 0;
        /// <summary>Put away by this user. Not unread any more, whatever it was.</summary>
        public const short Archived = 3;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
