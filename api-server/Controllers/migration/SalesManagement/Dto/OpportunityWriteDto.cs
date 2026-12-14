using System.ComponentModel.DataAnnotations;
using db_model.SalesManagement;

namespace api_server.SalesManagement
{
	/// <summary>The opportunity form (create and update share it). No attribute checks: every rule is in SalesRules.</summary>
	public abstract class OpportunityWriteDto : IValidatableObject
	{
		public string? Name { get; set; }
		public int CompanyId { get; set; }
		public short StageId { get; set; }
		public decimal? Amount { get; set; }
		public DateOnly? CloseDate { get; set; }
		/// <summary>Null = the caller.</summary>
		public int? OwnerUserId { get; set; }
		public List<int>? ProductIds { get; set; }

		public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SalesRules.Check(this);
	}

	/// <summary>A new opportunity.</summary>
	public class OpportunityCreateDto : OpportunityWriteDto
	{
	}

	/// <summary>Replaces the opportunity: the form plus the Version as loaded (required).</summary>
	public class OpportunityPutDto : OpportunityWriteDto
	{
		public string? Version { get; set; }

		public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (!SalesRules.TryParseVersion(Version, out _)) yield return new ValidationResult("Version is required and must be the Version of the opportunity as loaded.", ["Version"]);
			foreach (var e in base.Validate(validationContext)) yield return e;
		}
	}
}
