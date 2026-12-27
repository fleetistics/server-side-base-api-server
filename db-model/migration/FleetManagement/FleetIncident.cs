using db_model.Assets;
using db_model.Companies;

namespace db_model.FleetManagement
{
	/// <summary>An accident or reported interaction involving the fleet (Fleet ▸ Incidents). Never deleted.</summary>
	public class FleetIncident
	{
		public int Id { get; set; }

		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }
		/// <summary>INC-year-number, per company and year of creation.</summary>
		public string Code { get; set; } = default!;
		public short TypeId { get; set; }
		public string Summary { get; set; } = default!;
		/// <summary>The company's calendar date and clock time, as typed.</summary>
		public DateOnly IncidentDate { get; set; }
		public TimeOnly? IncidentTime { get; set; }
		public short SeverityId { get; set; }
		public short StatusId { get; set; }
		public string Location { get; set; } = default!;
		public string Description { get; set; } = default!;
		public int? CompanyAssetId { get; set; }
		public int? DriverUserId { get; set; }
		public string? ReportedBy { get; set; }
		public string? Witnesses { get; set; }
		public bool HasThirdParty { get; set; }
		public string? ThirdPartyName { get; set; }
		public string? ThirdPartyPhone { get; set; }
		public string? ThirdPartyInsurance { get; set; }
		public bool HasInjuries { get; set; }
		public string? InjuryDetails { get; set; }
		public bool HasAuthorityReport { get; set; }
		public string? AuthorityReportNumber { get; set; }
		public int CreatedByUserId { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
		public CompanyAsset? CompanyAsset { get; set; }
	}
}
