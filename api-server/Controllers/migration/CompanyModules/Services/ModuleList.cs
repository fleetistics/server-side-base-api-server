namespace api_server.CompanyModules
{
	/// <summary>A module a company can switch off, and the addresses of its menu items.</summary>
	public sealed record PortalModule(string Key, string[] Addresses);

	/// <summary>
	/// The modules of the portal. Never put here: Home, anything under /admin, the Connections page itself, or /support-training/training/dashboard
	/// (TrainingAccess reads training rights from the menu).
	/// </summary>
	public static class ModuleList
	{
		public static readonly IReadOnlyList<PortalModule> All =
		[
			new("ai-agent", ["/add-ons/ai-agent", "/ai-agent"]),
			new("citizen-manager", ["/citizen-manager", "/citizen-manager/tickets", "/citizen-manager/report-form", "/citizen-manager/reports"]),
			new("fleet", ["/fleet-management/status", "/fleet-management/administration", "/fleet-management/expenses", "/fleet-management/field-app-activity",
				"/fleet-management/geofences", "/fleet-management/groups", "/fleet-management/incidents", "/fleet-management/maintenance",
				"/fleet-management/work-orders", "/fleet-management/work-orders-board", "/fleet-management/reports", "/fleet-management/technicians"]),
			new("form-builder", ["/form-builder"]),
			new("fuel-cards", ["/fleet-management/fuel", "/fleet-management/fuel-cards", "/fuel/reports"]),
			new("inventory", ["/inventory", "/inventory/checkouts", "/inventory/orders", "/inventory/stock"]),
			new("kiosk", ["/kiosk"]),
			new("rideshare", ["/rideshare"]),
			new("roadside", ["/roadside", "/roadside/events", "/roadside/log", "/roadside/settings"]),
		];

		/// <summary>The name shown to people, as on the Connections page.</summary>
		public static string NameOf(string key) => key switch
		{
			"ai-agent" => "AI Agent", "citizen-manager" => "Citizen Manager", "fleet" => "Fleet Maintenance", "form-builder" => "Form Builder", "fuel-cards" => "Fuel Cards", "inventory" => "Inventory", "kiosk" => "Time Clock", "rideshare" => "Rideshare", "roadside" => "Roadside", _ => key,
		};

		public static PortalModule? Find(string key) => All.FirstOrDefault(m => m.Key == key);
	}
}
