using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class aidRouteItem
    {
        public int Id { get; set; }
        public required string RouteKey { get; set; }
        public required string ComponentName { get; set; }
        public string? RouteJsonParameters { get; set; }


        public int AiDesignId { get; set; }

        public int AiDesignUpdateId { get; set; }
        public short UpdateKind { get; set; }
        public string? UpdatedBy { get; set; }

        public short? AiDesignAreaId { get; set; }
        public short? MigrationStage { get; set; }
        public short StatusId { get; set; }
        public DateTime LatestUpdate { get; set; }
    }

    public static class EaidRouteItemUpdateKind
    {
        public const short New = 1;
        public const short ComponentUpdated = 2;

        public const short ParamsUpdated = 3;
        public const short BothUpdated = 4;
        public const short Removed = 13;
    }
}
