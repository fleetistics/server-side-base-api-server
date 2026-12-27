namespace api_server.CitizenManager
{
	public sealed record CitizenArea(string Code, string Name);
	public sealed record CitizenDepartment(string Code, string Name);
	public sealed record CitizenSub(string Code, string Name);
	public sealed record CitizenCategory(string Code, string AreaCode, string Name, string? DepartmentCode, IReadOnlyList<CitizenSub> Subs);

	/// <summary>The service areas, categories and departments of the design. The codes are stored: they never change; a name may.</summary>
	public static class CitizenLists
	{
		public static readonly IReadOnlyList<CitizenArea> Areas =
		[
			new("infra", "Infrastructure & Transportation"),
			new("sanitation", "Sanitation & Environmental"),
			new("parks", "Parks, Recreation & Public Spaces"),
			new("neighborhood", "Neighborhood & Property"),
			new("utilities", "Utilities & Public Works"),
			new("construction", "Construction & Development"),
			new("other", "Other"),
		];

		public static readonly IReadOnlyList<CitizenDepartment> Departments =
		[
			new("animal-services", "Animal Services"),
			new("bridge-and-structures", "Bridge & Structures"),
			new("building-inspection", "Building Inspection"),
			new("code-enforcement", "Code Enforcement"),
			new("environmental-services", "Environmental Services"),
			new("neighborhood-services", "Neighborhood Services"),
			new("parks-and-recreation", "Parks & Recreation"),
			new("power-utility", "Power Utility"),
			new("recycling", "Recycling"),
			new("sidewalk-and-ada", "Sidewalk & ADA"),
			new("signs-and-markings", "Signs & Markings"),
			new("solid-waste", "Solid Waste"),
			new("stormwater", "Stormwater"),
			new("street-maintenance", "Street Maintenance"),
			new("streetlighting", "Streetlighting"),
			new("traffic-signals", "Traffic Signals"),
			new("transit-facilities", "Transit Facilities"),
			new("wastewater", "Wastewater"),
			new("water-department", "Water Department"),
		];

		public static readonly IReadOnlyList<CitizenCategory> Categories =
		[
			new("roadway", "infra", "Roadway defects", "street-maintenance",
				[new("roadway.pothole", "Pothole"), new("roadway.sinkhole", "Sinkhole"), new("roadway.cracked-pavement", "Cracked pavement"), new("roadway.shoulder-erosion", "Shoulder erosion")]),
			new("signal", "infra", "Traffic signal issues", "traffic-signals",
				[new("signal.malfunctioning-light", "Malfunctioning light"), new("signal.poor-timing", "Poor timing"), new("signal.flashing-red-yellow", "Flashing red/yellow"), new("signal.signal-fully-dark", "Signal fully dark")]),
			new("streetlight", "infra", "Streetlight problems", "streetlighting",
				[new("streetlight.outage-light-out", "Outage / light out"), new("streetlight.flickering-light", "Flickering light"), new("streetlight.damaged-pole", "Damaged pole"), new("streetlight.on-during-daytime", "On during daytime")]),
			new("signage", "infra", "Signage concerns", "signs-and-markings",
				[new("signage.missing-stop-sign", "Missing stop sign"), new("signage.faded-speed-limit-sign", "Faded speed-limit sign"), new("signage.obstructed-sign", "Obstructed sign"), new("signage.damaged-knocked-down-sign", "Damaged / knocked-down sign")]),
			new("sidewalk", "infra", "Sidewalk hazards", "sidewalk-and-ada",
				[new("sidewalk.broken-concrete", "Broken concrete"), new("sidewalk.uneven-slab", "Uneven slab"), new("sidewalk.missing-ada-ramp", "Missing ADA ramp"), new("sidewalk.trip-hazard", "Trip hazard")]),
			new("bridge", "infra", "Bridge / overpass concerns", "bridge-and-structures",
				[new("bridge.structural-crack", "Structural crack"), new("bridge.loose-guardrail", "Loose guardrail"), new("bridge.water-pooling", "Water pooling"), new("bridge.debris-on-structure", "Debris on structure")]),
			new("obstruction", "infra", "Roadway obstructions", "street-maintenance",
				[new("obstruction.object-or-debris", "Object or debris"), new("obstruction.disabled-vehicle", "Disabled vehicle"), new("obstruction.accident", "Accident"), new("obstruction.person-on-road", "Person on road"), new("obstruction.animal-on-road", "Animal on road"), new("obstruction.vehicle-fire", "Vehicle fire"), new("obstruction.other-hazardous-condition", "Other hazardous condition")]),
			new("transit", "infra", "Public transit issues", "transit-facilities",
				[new("transit.bus-delays", "Bus delays"), new("transit.unsafe-stop", "Unsafe stop"), new("transit.damaged-shelter", "Damaged shelter"), new("transit.accessibility-concern", "Accessibility concern")]),
			new("trash", "sanitation", "Trash collection failures", "solid-waste",
				[new("trash.missed-pickup", "Missed pickup"), new("trash.overflowing-public-bin", "Overflowing public bin"), new("trash.damaged-cart", "Damaged cart")]),
			new("recycling", "sanitation", "Recycling issues", "recycling",
				[new("recycling.contamination", "Contamination"), new("recycling.missed-recycling-pickup", "Missed recycling pickup"), new("recycling.broken-container", "Broken container")]),
			new("dumping", "sanitation", "Illegal dumping", "code-enforcement",
				[new("dumping.construction-debris", "Construction debris"), new("dumping.furniture", "Furniture"), new("dumping.hazardous-waste", "Hazardous waste")]),
			new("stormwater", "sanitation", "Stormwater problems", "stormwater",
				[new("stormwater.clogged-drain", "Clogged drain"), new("stormwater.standing-water", "Standing water"), new("stormwater.flooding", "Flooding")]),
			new("pollution", "sanitation", "Pollution concerns", "environmental-services",
				[new("pollution.chemical-odor", "Chemical odor"), new("pollution.runoff", "Runoff"), new("pollution.air-quality-complaint", "Air quality complaint")]),
			new("playground", "parks", "Damaged playground equipment", "parks-and-recreation",
				[new("playground.broken-swing", "Broken swing"), new("playground.unsafe-slide", "Unsafe slide"), new("playground.damaged-surfacing", "Damaged surfacing")]),
			new("parkmaint", "parks", "Park maintenance", "parks-and-recreation",
				[new("parkmaint.overgrown-grass", "Overgrown grass"), new("parkmaint.fallen-tree", "Fallen tree"), new("parkmaint.broken-bench", "Broken bench")]),
			new("graffiti", "parks", "Graffiti / vandalism", "parks-and-recreation",
				[new("graffiti.public-building", "Public building"), new("graffiti.restroom", "Restroom"), new("graffiti.playground", "Playground")]),
			new("facility", "parks", "Facility issues", "parks-and-recreation",
				[new("facility.broken-restroom", "Broken restroom"), new("facility.locked-gate", "Locked gate"), new("facility.unsafe-sports-field", "Unsafe sports field")]),
			new("code", "neighborhood", "Code violations", "code-enforcement",
				[new("code.unsafe-structure", "Unsafe structure"), new("code.unpermitted-construction", "Unpermitted construction"), new("code.abandoned-building", "Abandoned building")]),
			new("lots", "neighborhood", "Overgrown lots", "code-enforcement",
				[new("lots.tall-grass", "Tall grass"), new("lots.invasive-plants", "Invasive plants"), new("lots.neglected-private-property", "Neglected private property")]),
			new("noise", "neighborhood", "Noise complaints", "neighborhood-services",
				[new("noise.loud-party", "Loud party"), new("noise.construction-noise", "Construction noise"), new("noise.after-hours-work", "After-hours work")]),
			new("animal", "neighborhood", "Animal concerns", "animal-services",
				[new("animal.stray-dog", "Stray dog"), new("animal.aggressive-animal", "Aggressive animal"), new("animal.dead-wildlife", "Dead wildlife")]),
			new("rental", "neighborhood", "Short-term rental issues", "code-enforcement",
				[new("rental.excessive-noise", "Excessive noise"), new("rental.parking-congestion", "Parking congestion"), new("rental.trash-overflow", "Trash overflow")]),
			new("water", "utilities", "Water service issues", "water-department",
				[new("water.leak", "Leak"), new("water.low-pressure", "Low pressure"), new("water.discolored-water", "Discolored water")]),
			new("sewer", "utilities", "Sewer problems", "wastewater",
				[new("sewer.backup", "Backup"), new("sewer.odor", "Odor"), new("sewer.broken-manhole", "Broken manhole")]),
			new("power", "utilities", "Power outages", "power-utility",
				[new("power.downed-line", "Downed line"), new("power.transformer-noise", "Transformer noise"), new("power.recurring-outage", "Recurring outage")]),
			new("pole", "utilities", "Utility pole damage", "power-utility",
				[new("pole.leaning-pole", "Leaning pole"), new("pole.exposed-cable", "Exposed cable")]),
			new("site", "construction", "Unsafe construction sites", "building-inspection",
				[new("site.missing-fencing", "Missing fencing"), new("site.debris-in-roadway", "Debris in roadway")]),
			new("constrnoise", "construction", "Construction noise / dust", "code-enforcement",
				[new("constrnoise.excessive-dust", "Excessive dust"), new("constrnoise.nighttime-work", "Nighttime work")]),
			new("developer", "construction", "Developer non-compliance", "building-inspection",
				[new("developer.failure-to-follow-approved-plans", "Failure to follow approved plans"), new("developer.runoff-issues", "Runoff issues")]),
			new("other", "other", "Other issue not listed", null,
				[new("other.other-issue-not-listed", "Other issue not listed")]),
		];

		public static CitizenCategory? Category(string? code) => Categories.FirstOrDefault(c => c.Code == code);
		public static string CategoryName(string code) => Category(code)?.Name ?? code;
		public static string SubName(string category, string code) => Category(category)?.Subs.FirstOrDefault(s => s.Code == code)?.Name ?? code;
		public static string AreaName(string category) => Areas.FirstOrDefault(a => a.Code == Category(category)?.AreaCode)?.Name ?? "";
		public static string? DepartmentName(string? code) => code == null ? null : Departments.FirstOrDefault(d => d.Code == code)?.Name ?? code;
	}
}
