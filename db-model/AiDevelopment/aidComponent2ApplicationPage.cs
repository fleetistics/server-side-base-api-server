using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class AidComponent2ApplicationPage
    {
        public int Id { get; set; }
        public int ApplicationPageId { get; set; }

        public int AidComponentId { get; set; }
        public int? AidRouteItemId { get; set; }

        public short StatusId { get; set; }

        public DateTime LatestUpdate { get; set; }
    }

    public static class EAidComponent2ApplicationPageStatus
    {
        public const short Active = 1;
        public const short Replaced = 2;

        public const short Removed = 3;
    }
}
