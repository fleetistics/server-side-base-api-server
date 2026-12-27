using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AppStructure
{
    public static class EAidComponentStatus
    {
        public const short Processed = 1;
        public const short Migrated = 2;
        public const short Ignored = 3;
        public const short Removed = 4;
    }
}
