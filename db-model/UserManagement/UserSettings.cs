using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.UserManagement
{
    public class UserSettings
    {
        public int Id { get; set; }

        public int? UserId { get; set; }
        /// <summary>Step 4: with UserId null this row is that company's default (between the user and the global tier); user rows keep it null.</summary>
        public int? CompanyId { get; set; }
        public required string Name { get; set; }
        public string? Value { get; set; }

        public short? ClientApplicationId { get; set; }
        public short? ClientDevicePlatformId { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
