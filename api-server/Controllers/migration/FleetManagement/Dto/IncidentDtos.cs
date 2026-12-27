using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	public class IncidentRowDto
	{
		public int Id { get; set; }
		/// <summary>INC-year-number.</summary>
		public required string Code { get; set; }
		public short TypeId { get; set; }
		public required string Summary { get; set; }
		public int? AssetId { get; set; }
		public string? AssetCode { get; set; }
		public string? DriverName { get; set; }
		public short SeverityId { get; set; }
		public short StatusId { get; set; }
		/// <summary>The departments with an accepted email.</summary>
		public required List<short> SharedWith { get; set; }
		public DateOnly IncidentDate { get; set; }
		public TimeOnly? IncidentTime { get; set; }
	}

	public class IncidentPageDto
	{
		public required List<IncidentRowDto> Items { get; set; }
		public int TotalMatching { get; set; }
	}

	public class IncidentTypeCountDto
	{
		public short TypeId { get; set; }
		public int Count { get; set; }
	}

	/// <summary>Over all incidents of the company.</summary>
	public class IncidentSummaryDto
	{
		public int Total { get; set; }
		/// <summary>Not Resolved and not Closed.</summary>
		public int Open { get; set; }
		public int CriticalOpen { get; set; }
		public int InjuryOpen { get; set; }
		/// <summary>By incident date, in the company's month.</summary>
		public int ThisMonth { get; set; }
		public required List<IncidentTypeCountDto> Types { get; set; }
	}

	public class IncidentFileDto
	{
		public int Id { get; set; }
		/// <summary>1 photo, 2 video, 3 PDF.</summary>
		public short KindId { get; set; }
		public required string Name { get; set; }
		public required string ContentType { get; set; }
		public long SizeBytes { get; set; }
	}

	public class IncidentChangeDto
	{
		/// <summary>1 created, 2 status, 3 severity.</summary>
		public short KindId { get; set; }
		public short? FromId { get; set; }
		public short? ToId { get; set; }
		public string? UserName { get; set; }
		public DateTime ChangedDate { get; set; }
	}

	public class IncidentShareDto
	{
		public int Id { get; set; }
		public short DepartmentId { get; set; }
		public string? ContactName { get; set; }
		public required string Email { get; set; }
		public string? Note { get; set; }
		public string? UserName { get; set; }
		public DateTime SharedDate { get; set; }
		/// <summary>1 sending, 2 accepted, 3 sent, 4 failed.</summary>
		public short StatusId { get; set; }
		public string? Problem { get; set; }
	}

	public class IncidentDto
	{
		public int Id { get; set; }
		public required string Code { get; set; }
		public short TypeId { get; set; }
		public required string Summary { get; set; }
		public DateOnly IncidentDate { get; set; }
		public TimeOnly? IncidentTime { get; set; }
		public short SeverityId { get; set; }
		public short StatusId { get; set; }
		public required string Location { get; set; }
		public required string Description { get; set; }
		public int? AssetId { get; set; }
		public string? AssetCode { get; set; }
		public int? DriverUserId { get; set; }
		public string? DriverName { get; set; }
		/// <summary>Null without a driver.</summary>
		public bool? DriverActive { get; set; }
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
		public string? CreatedByName { get; set; }
		public DateTime CreationDate { get; set; }
		public required List<IncidentFileDto> Files { get; set; }
		public required List<IncidentChangeDto> History { get; set; }
		public required List<IncidentShareDto> Shares { get; set; }
		public required string Version { get; set; }
	}

	/// <summary>A new incident. Status New; severity Medium when not sent.</summary>
	public class IncidentCreateDto : IValidatableObject
	{
		public short? TypeId { get; set; }
		public string? Summary { get; set; }
		public DateOnly? IncidentDate { get; set; }
		public TimeOnly? IncidentTime { get; set; }
		public short? SeverityId { get; set; }
		public string? Location { get; set; }
		public string? Description { get; set; }
		public int? AssetId { get; set; }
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

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => IncidentRules.Validate(this);
	}

	/// <summary>Only the fields sent change. Version is the incident's as loaded.</summary>
	public class IncidentPatchDto : IValidatableObject
	{
		public string? Version { get; set; }
		public Optional<short> TypeId { get; set; }
		public Optional<string> Summary { get; set; }
		public Optional<DateOnly> IncidentDate { get; set; }
		public Optional<TimeOnly?> IncidentTime { get; set; }
		public Optional<short> SeverityId { get; set; }
		public Optional<short> StatusId { get; set; }
		public Optional<string> Location { get; set; }
		public Optional<string> Description { get; set; }
		public Optional<int?> AssetId { get; set; }
		public Optional<int?> DriverUserId { get; set; }
		public Optional<string?> ReportedBy { get; set; }
		public Optional<string?> Witnesses { get; set; }
		public Optional<bool> HasThirdParty { get; set; }
		public Optional<string?> ThirdPartyName { get; set; }
		public Optional<string?> ThirdPartyPhone { get; set; }
		public Optional<string?> ThirdPartyInsurance { get; set; }
		public Optional<bool> HasInjuries { get; set; }
		public Optional<string?> InjuryDetails { get; set; }
		public Optional<bool> HasAuthorityReport { get; set; }
		public Optional<string?> AuthorityReportNumber { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => IncidentRules.Validate(this);
	}

	public class IncidentDepartmentDto
	{
		public short DepartmentId { get; set; }
		public string? ContactName { get; set; }
		public string? Email { get; set; }
	}

	/// <summary>Only the departments to change; an empty name or address clears it.</summary>
	public class IncidentDepartmentsPatchDto : IValidatableObject
	{
		public List<IncidentDepartmentDto>? Departments { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => IncidentRules.Validate(this);
	}

	public class IncidentShareCreateDto : IValidatableObject
	{
		public List<short>? DepartmentIds { get; set; }
		public string? Note { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => IncidentRules.Validate(this);
	}
}
