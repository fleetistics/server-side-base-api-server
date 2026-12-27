using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.AppDevelopment
{
    public class DevWorkItem
    {
        public int Id { get; set; }
        public DateTime Date { get; set; }
        public string Description { get; set; }

        public short DevKind { get; set; }
        public short StatusId { get; set; }
        public DateTime LatestUpdate { get; set; }
    }

    public static class EDevKind
    {
        public const short Development = 1;
        public const short Issue = 2;

        public const short Migration = 3;
        public const short Refactoring = 4;
    }
    public static class EDevWorkItemStatus
    {
        public const short Developing = 1;
        public const short Completed = 2;

        public const short Cancelled = 3;
    }
}
