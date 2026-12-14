using System.ComponentModel.DataAnnotations;
using db_model.OrgStructure;

namespace api_server.OrgAssets
{
	/// <summary>
	/// A transfer or loan. Exactly one of <see cref="AssetId"/> and <see cref="UserId"/>. A user can only be transferred. The From unit is never sent: the server reads it
	/// (the asset's branch, or the user's main unit). A loan needs <see cref="Until"/>; a transfer has none.
	/// </summary>
	public class OrgTransferCreateDto : IValidatableObject
	{
		[Range(OrgTransferKind.MinId, OrgTransferKind.MaxId)]
		public short KindId { get; set; }

		[Range(1, int.MaxValue)]
		public int? AssetId { get; set; }

		[Range(1, int.MaxValue)]
		public int? UserId { get; set; }

		[Range(1, int.MaxValue)]
		public int ToOrgUnitId { get; set; }

		/// <summary>Loan only, yyyy-MM-dd: the day the asset must be back. Must be later than today in the company's time zone (checked by the service).</summary>
		public DateOnly? Until { get; set; }

		[MaxLength(OrgTransferLimits.Reason * 3)]
		public string? Reason { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if ((AssetId == null) == (UserId == null)) yield return new ValidationResult("Choose an asset or a user, not both or neither.", [nameof(AssetId)]);
			if (UserId != null && KindId == OrgTransferKind.Loan) yield return new ValidationResult("A user can only be transferred.", [nameof(KindId)]);
			if (KindId == OrgTransferKind.Loan && Until == null) yield return new ValidationResult("Choose the day the loan ends.", [nameof(Until)]);
			if (KindId == OrgTransferKind.Transfer && Until != null) yield return new ValidationResult("Only a loan has a return date.", [nameof(Until)]);
			if (Until != null && Until > OrgTransferLimits.MaxUntil) yield return new ValidationResult($"The return date cannot be after {OrgTransferLimits.MaxUntil:yyyy-MM-dd}.", [nameof(Until)]);
			if (OrgTransferRules.NormalizeReason(Reason) is { } r && r.Length > OrgTransferLimits.Reason)
				yield return new ValidationResult($"The reason can have at most {OrgTransferLimits.Reason} characters.", [nameof(Reason)]);
		}
	}
}
