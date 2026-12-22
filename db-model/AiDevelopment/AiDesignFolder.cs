using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class AiDesignFolder
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public int AiDesignId { get; set; }
        

        public short IsDefault { get; set; }
        public DateTime LatestUpdate { get; set; }
    }
}
