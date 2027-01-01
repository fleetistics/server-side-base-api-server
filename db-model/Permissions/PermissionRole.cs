using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.Companies
{
    public class PermissionRole
    {
        public int Id { get; set; }
        public required string Name { get; set; }
        public int? CompanyId { get; set; }
        public bool? IsDefault { get; set; }
        public string? Description { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
