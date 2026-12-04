using System;
using System.Collections.Generic;
using System.Text;

namespace db_model.Companies.refs
{
	public class CompanyPermissionLevel
	{
		public const short SiteOwner = 1;
		public const short Dealer = 2;
		public const short Account = 3;

		public short Id { get; set; }
		public string Name { get; set; } = default!;
		public DateTime LatestUpdate { get; set; }
	}
}
