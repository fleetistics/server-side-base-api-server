using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AiDevelopment
{
    public class AidArea
    {

        public short Id { get; set; }

        public required string Name { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
