using System.ComponentModel.DataAnnotations;
using exs.commons.Json;

namespace api_server.FleetManagement
{
	/// <summary>WGS84 degrees.</summary>
	public class GeofencePointDto
	{
		public double Longitude { get; set; }
		public double Latitude { get; set; }
	}

	/// <summary>A circle (ShapeId 1: Center and RadiusMeters) or a polygon (ShapeId 2: Points, the ring without its closing point).</summary>
	public class GeofenceGeometryDto
	{
		public short ShapeId { get; set; }
		public GeofencePointDto? Center { get; set; }
		public double? RadiusMeters { get; set; }
		public List<GeofencePointDto?>? Points { get; set; }
	}

	/// <summary>Which assets the zone watches: 1 all, 2 one fleet group (FleetGroupId; absent in an answer once the group is deleted), 3 chosen assets (AssetIds).</summary>
	public class GeofenceAppliesToDto
	{
		public short KindId { get; set; }
		public int? FleetGroupId { get; set; }
		public List<int>? AssetIds { get; set; }
	}

	public class FleetGeofenceDto
	{
		public int Id { get; set; }
		public required string Name { get; set; }
		public short TypeId { get; set; }
		public short AlertOnId { get; set; }
		public bool IsActive { get; set; }
		public required GeofenceGeometryDto Geometry { get; set; }
		public required GeofenceAppliesToDto AppliesTo { get; set; }
	}

	public class GeofenceBoundsDto
	{
		public double West { get; set; }
		public double South { get; set; }
		public double East { get; set; }
		public double North { get; set; }
	}

	public class FleetGeofenceListDto
	{
		public required List<FleetGeofenceDto> Zones { get; set; }
		/// <summary>The box around the current positions of the company's assets the check looks at; absent when there are none.</summary>
		public GeofenceBoundsDto? AssetBounds { get; set; }
	}

	/// <summary>A new zone. Active unless IsActive is false.</summary>
	public class FleetGeofenceCreateDto : IValidatableObject
	{
		[MaxLength(db_model.FleetManagement.FleetGeofenceLimits.Name + db_model.FleetManagement.FleetGeofenceLimits.RawSlack)]
		public string? Name { get; set; }
		public short TypeId { get; set; }
		public short AlertOnId { get; set; }
		public bool? IsActive { get; set; }
		public GeofenceGeometryDto? Geometry { get; set; }
		public GeofenceAppliesToDto? AppliesTo { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
			GeofenceRules.CheckName(Name)
				.Concat(GeofenceRules.CheckType(TypeId))
				.Concat(GeofenceRules.CheckAlertOn(AlertOnId))
				.Concat(GeofenceRules.CheckGeometry(Geometry))
				.Concat(GeofenceRules.CheckAppliesTo(AppliesTo));
	}

	/// <summary>Partial update: only the fields sent change. Geometry and AppliesTo are whole objects. A change to them, to AlertOnId or to IsActive starts the zone's inside/outside over.</summary>
	public class FleetGeofencePatchDto : IValidatableObject
	{
		public Optional<string> Name { get; set; }
		public Optional<short?> TypeId { get; set; }
		public Optional<short?> AlertOnId { get; set; }
		public Optional<bool?> IsActive { get; set; }
		public Optional<GeofenceGeometryDto> Geometry { get; set; }
		public Optional<GeofenceAppliesToDto> AppliesTo { get; set; }

		// Optional<T> skips the implicit attribute checks, so the rules are written here.
		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			var results = new List<ValidationResult>();
			if (Name.IsSet) results.AddRange(GeofenceRules.CheckName(Name.Value));
			if (TypeId.IsSet) results.AddRange(GeofenceRules.CheckType(TypeId.Value));
			if (AlertOnId.IsSet) results.AddRange(GeofenceRules.CheckAlertOn(AlertOnId.Value));
			if (IsActive.IsSet && IsActive.Value == null) results.Add(new ValidationResult("Choose on or off.", [nameof(IsActive)]));
			if (Geometry.IsSet) results.AddRange(GeofenceRules.CheckGeometry(Geometry.Value));
			if (AppliesTo.IsSet) results.AddRange(GeofenceRules.CheckAppliesTo(AppliesTo.Value));
			return results;
		}
	}

	public class FleetGeofenceEventDto
	{
		public int Id { get; set; }
		/// <summary>UTC time of the position.</summary>
		public DateTime EventDate { get; set; }
		/// <summary>1 enter, 2 exit.</summary>
		public short DirectionId { get; set; }
		public bool IsAlert { get; set; }
		public required string AssetCode { get; set; }
		public string? DriverName { get; set; }
		public required string GeofenceName { get; set; }
		/// <summary>Absent once the zone is deleted.</summary>
		public int? GeofenceId { get; set; }
	}

	public class FleetGeofenceActivityDto
	{
		/// <summary>The company's time zone, in which "today" is counted and times are shown.</summary>
		public required string TimeZoneId { get; set; }
		public DateOnly Today { get; set; }
		public int EventsToday { get; set; }
		public int AlertsToday { get; set; }
		/// <summary>The latest 50, newest first.</summary>
		public required List<FleetGeofenceEventDto> Events { get; set; }
	}
}
