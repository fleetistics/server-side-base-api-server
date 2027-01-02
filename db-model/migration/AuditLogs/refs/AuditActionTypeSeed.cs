namespace db_model.AuditLogs
{
	/// <summary>The seeded action types (Ids are stable: append new ones with the next Id, never renumber or reuse).</summary>
	public static class AuditActionTypeSeed
	{
		public const short SessionSignedOut = 48;
		public const short SignupApproved = 49;
		public const short SignupBlocked = 50;
		public const short SignupUnblocked = 51;
		public const short SignupSettingsChanged = 52;
		public const short SecuritySettingsChanged = 53;
		public const short AccountPaymentSettingsChanged = 54;
		public const short AccessFeeStarted = 55;
		public const short AccountReactivated = 56;
		public const short ServicePricingChanged = 57;
		public const short AccountServicesChanged = 58;
		public const short SalesTaxSettingsSaved = 59;
		public const short OrgLimitChanged = 60;

		public static AuditActionType[] All() =>
		[
			new AuditActionType { Id = 1, CategoryId = 1, Name = "User login" },
			new AuditActionType { Id = 2, CategoryId = 1, Name = "Failed login" },
			new AuditActionType { Id = 3, CategoryId = 2, Name = "MFA requirement enabled" },
			new AuditActionType { Id = 4, CategoryId = 2, Name = "IP allowlist updated" },
			new AuditActionType { Id = 5, CategoryId = 2, Name = "Billing payment method updated" },
			new AuditActionType { Id = 6, CategoryId = 2, Name = "SSO enforcement enabled" },
			new AuditActionType { Id = 7, CategoryId = 2, Name = "Session timeout changed" },
			new AuditActionType { Id = 8, CategoryId = 2, Name = "Integration token refreshed" },
			new AuditActionType { Id = 9, CategoryId = 2, Name = "Password policy updated" },
			new AuditActionType { Id = 10, CategoryId = 2, Name = "Notification rule added" },
			new AuditActionType { Id = 11, CategoryId = 2, Name = "Canned message added" },
			new AuditActionType { Id = 12, CategoryId = 2, Name = "Portal link created" },
			new AuditActionType { Id = 13, CategoryId = 2, Name = "Integration removed" },
			new AuditActionType { Id = 14, CategoryId = 3, Name = "User invited" },
			new AuditActionType { Id = 15, CategoryId = 3, Name = "User clearance changed" },
			new AuditActionType { Id = 16, CategoryId = 3, Name = "User suspended" },
			new AuditActionType { Id = 17, CategoryId = 3, Name = "User reactivated" },
			new AuditActionType { Id = 18, CategoryId = 3, Name = "New user created" },
			new AuditActionType { Id = 19, CategoryId = 3, Name = "Clearance created" },
			new AuditActionType { Id = 20, CategoryId = 3, Name = "MFA enrolled for user" },
			new AuditActionType { Id = 21, CategoryId = 4, Name = "Report exported" },
			new AuditActionType { Id = 22, CategoryId = 4, Name = "Statement exported" },
			new AuditActionType { Id = 23, CategoryId = 4, Name = "Driver records exported" },
			new AuditActionType { Id = 24, CategoryId = 4, Name = "Fleet report exported" },
			new AuditActionType { Id = 25, CategoryId = 4, Name = "Accounting export" },
			new AuditActionType { Id = 26, CategoryId = 5, Name = "Fleet asset updated" },
			new AuditActionType { Id = 27, CategoryId = 5, Name = "Work order created" },
			new AuditActionType { Id = 28, CategoryId = 5, Name = "Driver record updated" },
			new AuditActionType { Id = 29, CategoryId = 5, Name = "Invoice created" },
			new AuditActionType { Id = 30, CategoryId = 5, Name = "Fleet asset added" },
			new AuditActionType { Id = 31, CategoryId = 5, Name = "Work order closed" },
			new AuditActionType { Id = 32, CategoryId = 5, Name = "Geofence created" },
			new AuditActionType { Id = 33, CategoryId = 5, Name = "Payment recorded" },
			new AuditActionType { Id = 34, CategoryId = 5, Name = "Maintenance scheduled" },
			new AuditActionType { Id = 35, CategoryId = 5, Name = "Contact updated" },
			new AuditActionType { Id = 36, CategoryId = 5, Name = "Fleet group created" },
			new AuditActionType { Id = 37, CategoryId = 5, Name = "Quote created" },
			new AuditActionType { Id = 38, CategoryId = 5, Name = "Fleet asset retired" },
			new AuditActionType { Id = 39, CategoryId = 5, Name = "Driver added" },
			new AuditActionType { Id = 40, CategoryId = 5, Name = "Invoice voided" },
			new AuditActionType { Id = 41, CategoryId = 5, Name = "Work order updated" },
			new AuditActionType { Id = 42, CategoryId = 5, Name = "Driver training assigned" },
			new AuditActionType { Id = 43, CategoryId = 6, Name = "User auto-suspended" },
			new AuditActionType { Id = 44, CategoryId = 6, Name = "Scheduled backup completed" },
			new AuditActionType { Id = 45, CategoryId = 6, Name = "API token auto-revoked" },
			new AuditActionType { Id = 46, CategoryId = 6, Name = "Subscription auto-renewed" },
			new AuditActionType { Id = 47, CategoryId = 6, Name = "Account lockout triggered" },
			new AuditActionType { Id = SessionSignedOut, CategoryId = 1, Name = "Session signed out" },
			new AuditActionType { Id = SignupApproved, CategoryId = 3, Name = "Signup approved" },
			new AuditActionType { Id = SignupBlocked, CategoryId = 3, Name = "Signup blocked" },
			new AuditActionType { Id = SignupUnblocked, CategoryId = 3, Name = "Signup unblocked" },
			new AuditActionType { Id = SignupSettingsChanged, CategoryId = 2, Name = "Signup review settings changed" },
			new AuditActionType { Id = SecuritySettingsChanged, CategoryId = 2, Name = "Security settings changed" },
			new AuditActionType { Id = AccountPaymentSettingsChanged, CategoryId = 2, Name = "Account payment settings changed" },
			new AuditActionType { Id = AccessFeeStarted, CategoryId = 2, Name = "Access fee started" },
			new AuditActionType { Id = AccountReactivated, CategoryId = 2, Name = "Account reactivated" },
			new AuditActionType { Id = ServicePricingChanged, CategoryId = 2, Name = "Service pricing changed" },
			new AuditActionType { Id = AccountServicesChanged, CategoryId = 2, Name = "Account services changed" },
			new AuditActionType { Id = SalesTaxSettingsSaved, CategoryId = 2, Name = "Sales tax settings saved" },
			new AuditActionType { Id = OrgLimitChanged, CategoryId = 2, Name = "Organization limit changed" },
		];
	}
}
