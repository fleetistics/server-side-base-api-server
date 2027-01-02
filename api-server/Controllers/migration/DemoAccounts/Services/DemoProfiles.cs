namespace api_server.DemoAccounts
{
	/// <summary>One industry a demo can be prepared for. The staff page suggests one from the description with these keywords.</summary>
	public sealed record DemoProfile(string Code, string Label, bool Government, string[] Keywords, string NamePattern, string CustomersLabel, string[] Customers,
		string[] Services, string Truck, string Van, string Pickup, string[] Yards);

	/// <summary>An industry staff may name for a prospect; <paramref name="Profile"/> is the sample data it starts with, null where the description decides.</summary>
	public sealed record DemoSector(string Code, string Label, string? Profile);

	public static class DemoSectors
	{
		public const string Other = "other";

		public static readonly IReadOnlyList<DemoSector> All =
		[
			new("bus", "Bus transportation", null),
			new("construction", "Construction", "construction"),
			new("emergency", "Emergency services", "public-safety"),
			new("government", "Government fleets", "public-works"),
			new("landscaping", "Landscaping", "landscaping"),
			new("medical", "Medical transportation", null),
			new("pest", "Pest control", "pest-control"),
			new("plumbing-hvac", "Plumbing & HVAC", "hvac"),
			new("regional", "Regional transportation", null),
			new("waste", "Waste and recycling", "sanitation"),
			new(Other, "Other", null),
		];

		public static DemoSector? Find(string? code) => All.FirstOrDefault(s => s.Code == code);

		/// <summary>The industry as shown: the chosen one (its short text for "Other"), else the sample data profile's name.</summary>
		public static string Shown(string? sector, string? other, string profile) =>
			sector == Other && other != null ? other : Find(sector)?.Label ?? DemoProfiles.Find(profile)?.Label ?? profile;
	}

	/// <summary>The 14 industries of the design (demo-profiles.js). They live here only.</summary>
	public static class DemoProfiles
	{
		public static readonly IReadOnlyList<DemoProfile> All =
		[
			new("public-works", "Government — Public Works", true, ["public works", "road and bridge", "road & bridge", "streets", "county", "municipal", "city of", "town of", "township", "stormwater", "highway department", "government", "agency"], "{place} Public Works", "Departments",
				["Parks & Recreation", "Utilities Department", "Solid Waste Division", "Road & Bridge Division", "Stormwater Management", "Facilities Management", "Sheriff's Office Fleet", "Fire Rescue", "Emergency Management", "Building Inspections", "Library Services", "Mosquito Control"],
				["Pothole repair request", "Storm drain inspection", "Emergency debris removal", "Sign and signal repair", "Right-of-way mowing"],
				"International HV Dump Truck", "Ford Transit Crew Van", "Ford F-250 Super Duty", ["{place} Fleet Services Center", "{place} Road & Bridge Yard", "North Operations Yard", "South Operations Yard", "Transfer Station"]),
			new("utility", "Utility — Water / Electric / Gas", true, ["utility", "utilities", "water department", "water authority", "electric cooperative", "co-op", "gas company", "wastewater", "sewer", "meter reading", "power"], "{place} Utilities", "Service areas",
				["North Service Area", "South Service Area", "Water Treatment Plant", "Wastewater Plant", "Meter Services", "Line Maintenance", "Lift Station Crew", "Customer Service", "Engineering", "Warehouse & Stores", "Substation Crew", "Hydrant Program"],
				["Main break response", "Meter replacement", "Hydrant flushing", "Service line repair", "Lift station check"],
				"Freightliner M2 Bucket Truck", "Ford Transit Service Van", "Chevrolet Silverado 2500", ["{place} Operations Center", "Water Plant Yard", "Wastewater Yard", "North Service Yard", "Warehouse & Stores"]),
			new("sanitation", "Waste & Sanitation", false, ["waste", "sanitation", "garbage", "trash", "recycling", "hauling", "dumpster", "roll-off", "roll off", "landfill", "septic"], "{place} Waste Services", "Customers",
				["Riverside HOA", "Lakeview Plaza", "Oak Hollow Apartments", "Summit Medical Park", "Harbor Point Marina", "Pine Ridge Elementary", "Gateway Industrial Park", "Sunset Retail Center", "Bay Breeze Condos", "Westgate Mall", "Northside Church", "Valley Distribution"],
				["Roll-off delivery", "Container swap", "Bulk pickup", "Recycling route", "Missed pickup callback"],
				"Mack LR Refuse Truck", "Ram ProMaster Service Van", "Ford F-350 Roll-off Tender", ["{place} Hauling Yard", "Transfer Station", "Recycling Center", "Container Yard", "Maintenance Shop"]),
			new("public-safety", "Government — Public Safety", true, ["sheriff", "police", "law enforcement", "fire department", "fire rescue", "ems", "ambulance", "public safety", "emergency services", "911"], "{place} Public Safety Fleet", "Divisions",
				["Patrol Division", "Investigations", "Fire Station 1", "Fire Station 2", "EMS Operations", "Training Academy", "Marine Unit", "K-9 Unit", "Traffic Division", "Community Services", "Support Services", "Emergency Management"],
				["Upfit installation", "Emergency lighting repair", "Pre-shift inspection", "Radio installation", "Post-incident inspection"],
				"Ford F-550 Rescue Truck", "Ford Transit Command Van", "Chevrolet Tahoe PPV", ["{place} Fleet Maintenance", "Headquarters Motor Pool", "District 1 Station", "District 2 Station", "Training Center"]),
			new("hvac", "HVAC contractor", false, ["hvac", "heating", "air conditioning", "a/c", "ac repair", "cooling", "furnace", "heat pump", "mechanical contractor"], "{place} Heating & Air", "Customers",
				["Johnson Residence", "Maple Street Dental", "Harbor View Apartments", "Sunrise Senior Living", "Oak Park Office Center", "Riverside Elementary", "Bayshore Medical", "Greenfield Homes", "Westwood Plaza", "Martinez Residence", "Lakeside Church", "Cypress Point HOA"],
				["A/C tune-up", "No-cool emergency call", "Heat pump install estimate", "Duct cleaning", "Maintenance agreement visit"],
				"Isuzu NPR Box Truck", "Ford Transit Service Van", "Ford F-150", ["{place} Shop", "North Warehouse", "South Warehouse", "Install Crew Yard", "Parts Counter"]),
			new("plumbing", "Plumbing contractor", false, ["plumbing", "plumber", "drain", "sewer cleaning", "water heater", "backflow", "pipe"], "{place} Plumbing", "Customers",
				["Thompson Residence", "Bayside Bistro", "Palm Court Apartments", "Lakewood Elementary", "Coastal Urgent Care", "Hillside Homes", "Riverfront Hotel", "Nguyen Residence", "Grace Community Church", "Market Square", "Pinecrest HOA", "Harbor Fitness"],
				["Drain clearing", "Water heater replacement", "Leak detection", "Backflow test", "Emergency burst pipe"],
				"Isuzu NPR Jetter Truck", "Ford Transit Plumbing Van", "Ram 2500", ["{place} Shop", "Parts Warehouse", "North Dispatch", "South Dispatch", "Jetter Yard"]),
			new("electrical", "Electrical contractor", false, ["electrical", "electrician", "electric contractor", "wiring", "generator install", "solar", "lighting"], "{place} Electric", "Customers",
				["Carter Residence", "Summit Office Park", "Bayview Warehouse", "Lincoln High School", "Gulf Breeze Hotel", "Parkside Clinic", "Riverbend Homes", "Oakmont Plaza", "Delgado Residence", "Harbor Industrial", "St. Mark's Church", "Westshore HOA"],
				["Panel upgrade", "Generator install estimate", "Lighting retrofit", "Outage troubleshooting", "EV charger install"],
				"Freightliner M2 Bucket Truck", "Ford Transit Electrical Van", "Chevrolet Silverado 2500", ["{place} Shop", "Material Yard", "North Dispatch", "South Dispatch", "Bucket Truck Yard"]),
			new("landscaping", "Landscaping & grounds", false, ["landscap", "lawn", "mowing", "grounds", "irrigation", "tree service", "arborist", "snow removal", "nursery"], "{place} Landscape Co.", "Customers",
				["Willow Creek HOA", "Bayfront Office Park", "Magnolia Apartments", "St. Luke's Hospital", "Pine Valley Golf Club", "Riverside Elementary", "Harbor Town Center", "Oak Grove Cemetery", "Sunset Shores Condos", "Lakepoint Business Park", "Davis Residence", "Heritage Church"],
				["Weekly mowing", "Irrigation repair", "Tree trimming", "Seasonal color install", "Storm cleanup"],
				"Isuzu NPR Landscape Truck", "Ford Transit Crew Van", "Ford F-250 with trailer", ["{place} Yard", "Nursery", "North Crew Yard", "South Crew Yard", "Equipment Shop"]),
			new("construction", "Construction & heavy equipment", false, ["construction", "contractor", "excavation", "paving", "concrete", "general contractor", "site work", "heavy equipment", "earthwork", "demolition"], "{place} Construction", "Projects / clients",
				["Harbor Point Development", "County Road 54 Widening", "Lakeside Medical Campus", "Riverwalk Phase II", "Northgate Distribution Center", "Sunrise Elementary Addition", "Bayshore Townhomes", "Westfield Logistics Park", "Cypress Creek Bridge", "Main Street Streetscape", "Palm Grove Apartments", "Airport Taxiway C"],
				["Site walk", "Equipment mobilization", "Change order estimate", "Daily site report", "Punch list visit"],
				"Kenworth T880 Dump Truck", "Ford Transit Crew Van", "Ford F-350 Super Duty", ["{place} Equipment Yard", "Main Shop", "North Laydown Yard", "South Laydown Yard", "Fuel Depot"]),
			new("pest-control", "Pest control", false, ["pest", "termite", "exterminator", "mosquito", "lawn treatment", "fumigation", "wildlife"], "{place} Pest Solutions", "Customers",
				["Wilson Residence", "Bayside Restaurant Group", "Oak Terrace Apartments", "Sunnyvale School", "Gulf Coast Foods", "Harbor Inn", "Pinewood HOA", "Patel Residence", "Lakeshore Clinic", "Market Street Bakery", "Riverside Storage", "Grace Daycare"],
				["Quarterly pest service", "Termite inspection", "Mosquito treatment", "Rodent exclusion", "Callback visit"],
				"Isuzu NPR Spray Truck", "Ford Transit Connect", "Toyota Tacoma", ["{place} Office", "Chemical Storage", "North Branch", "South Branch", "Fumigation Yard"]),
			new("delivery", "Delivery & logistics", false, ["delivery", "courier", "logistics", "freight", "trucking", "distribution", "last mile", "carrier", "transport", "moving"], "{place} Logistics", "Shippers",
				["Bayshore Distributors", "Sunrise Foods", "Harbor Medical Supply", "Gulfside Building Supply", "Metro Office Products", "Coastal Beverage Co.", "Northland Auto Parts", "Palm Furniture", "Riverside Pharmacy", "Apex Electronics", "Green Valley Farms", "Summit Retail"],
				["Scheduled delivery", "Same-day courier", "Freight pickup", "Proof-of-delivery exception", "Return pickup"],
				"Freightliner M2 106 Box Truck", "Mercedes Sprinter Cargo Van", "Ram 1500", ["{place} Terminal", "Cross-dock", "North Hub", "South Hub", "Trailer Yard"]),
			new("equipment-rental", "Equipment rental", false, ["rental", "rent equipment", "equipment rental", "rental yard", "party rental", "tool rental", "lift rental"], "{place} Equipment Rentals", "Renters",
				["Harbor Builders", "Sunshine Events", "County Road Contractors", "Bayside Roofing", "Lakeland Paving", "Green Acres Landscaping", "Metro Electric", "Coastal Restoration", "Palm Construction", "Riverside Plumbing", "Summit Painting", "Gulf Marine Services"],
				["Equipment delivery", "Pickup at end of rental", "Return inspection", "Field repair call", "Rental quote"],
				"Peterbilt 348 Rollback", "Ford Transit Service Van", "Ford F-450 Delivery Truck", ["{place} Rental Yard", "North Branch", "South Branch", "Service Shop", "Delivery Staging"]),
			new("towing", "Towing & roadside", false, ["towing", "tow truck", "roadside assistance", "wrecker", "recovery", "impound"], "{place} Towing & Recovery", "Accounts",
				["Motor Club Dispatch", "State Highway Patrol", "Bayside Auto Body", "Harbor Dealership", "County Sheriff Rotation", "Fleet Lease Partners", "Sunrise Apartments (private property)", "Gulf Insurance", "Metro Transit", "Riverside Collision", "Interstate Trucking", "Cash customers"],
				["Light-duty tow", "Heavy recovery", "Jump start", "Lockout", "Tire change"],
				"Peterbilt 567 Heavy Wrecker", "Ford Transit Service Van", "Ram 5500 Rollback", ["{place} Impound Lot", "Main Yard", "North Lot", "South Lot", "Heavy Recovery Yard"]),
			new("field-service", "Field service (general)", false, [], "{place} Field Services", "Customers",
				["Anchor Properties", "Bayside Medical", "Harbor Apartments", "Lakeview Schools", "Summit Office Park", "Riverside Retail", "Oak Hill HOA", "Gulf Hospitality", "Pine Industrial", "Westgate Plaza", "Northshore Church", "Valley Storage"],
				["Service call", "Preventive maintenance visit", "Site assessment", "Emergency repair callout", "Estimate walkthrough"],
				"Isuzu NPR Box Truck", "Ford Transit Service Van", "Ford F-250", ["{place} Shop", "Main Warehouse", "North Yard", "South Yard", "Parts Room"]),
		];

		public static DemoProfile? Find(string? code) => All.FirstOrDefault(p => p.Code == code);
	}
}
