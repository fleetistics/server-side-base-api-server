using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class aidMenuItem
    {
        public string RouteKey { get; set; }
        public string Label { get; set; }
        public string? Icon { get; set; }

        public int Id { get; set; }
        public int? ParentId { get; set; }
        public int AiDesignId { get; set; }
        public int? ApplicationMenuItemId { get; set; }


        public int AiDesignUpdateId { get; set; }
        public short UpdateKind { get; set; }
        public string? UpdatedBy { get; set; }


        public DateTime LatestUpdate { get; set; }
    }

    public static class EaidMenuItemUpdateKind
    {
        public const short New = 1;
        public const short LabelUpdated = 2;

        public const short ParentUpdated = 3;
        public const short BothUpdated = 4;
        public const short Removed = 13;
    }
}
