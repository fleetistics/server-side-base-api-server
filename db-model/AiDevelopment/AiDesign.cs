using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class AiDesign
    {
        public int Id { get; set; }
        public required string Name { get; set; }
        public required string DesignKey { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
