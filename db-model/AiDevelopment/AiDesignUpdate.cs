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

        public string SummaryOfChanges { get; set; }
        public string ChangeLog { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
