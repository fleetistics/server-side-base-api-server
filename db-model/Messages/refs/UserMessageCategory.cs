namespace db_model.Messages
{
    public class UserMessageCategory
    {
        public const short WorkOrder = 1;
        public const short Alert = 2;
        public const short General = 3;
        public const short Maintenance = 4;
        public const short Dispatch = 5;
        public const short Safety = 6;
        public const short MissionMessage = 7;

        public short Id { get; set; }
        public string Name { get; set; } = default!;
        public DateTime LatestUpdate { get; set; }
    }
}
