using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class aidComponent
    {
        public int Id { get; set; }
        public required string ComponentName { get; set; }


        public int AiDesignId { get; set; }

        public int AiDesignUpdateId { get; set; }
        public short UpdateKind { get; set; }
        public string? UpdatedBy { get; set; } 



        public short StatusId { get; set; }
        public DateTime LatestUpdate { get; set; }
    }

    public static class EaidComponentUpdateKind
    {
        public const short New = 1;
        public const short Updated = 2;
        public const short Removed = 13;
    }
}
