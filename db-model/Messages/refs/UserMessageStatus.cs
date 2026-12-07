

namespace db_model.Messages
{
    
    public class UserMessageStatus
    {
        public const short Active = 1;

        public short Id { get; set; }
        public required string Name { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
