using System.ComponentModel.DataAnnotations;

namespace api_server.AccountManagement
{
	/// <summary>The whole billing form plus the Version loaded. Rules in CompanyAccountRules.</summary>
	public class AccountBillingSettingsPutDto : IValidatableObject
	{
		public bool TaxExempt { get; set; }
		/// <summary>0..100, at most 2 decimals.</summary>
		public decimal DiscountPercent { get; set; }
		/// <summary>1..5.</summary>
		public short PaymentTermId { get; set; }
		/// <summary>Required.</summary>
		public long? Version { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => CompanyAccountRules.Check(this);
	}
}
