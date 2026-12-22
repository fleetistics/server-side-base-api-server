using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AppStructure
{
    public static class ECodeSyncStatus
    {
        public const short Manual = 0;
        public const short Created = 1;
        public const short Unchanged = 2;
        public const short Updated = 3;
        public const short NotFound = 4;
    }
}
