using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class AiDesignUpdate
    {
        public int Id { get; set; }
        public DateTime Date { get; set; }
        public int AiDesignId { get; set; }
        public short StatusId { get; set; }

        public string LastDesignChangeLabel { get; set; }
        public string LastDesignChangeHash { get; set; }

        public string BriefDescriptionOfChanges { get; set; }
        public string DescriptionOfChanges { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
