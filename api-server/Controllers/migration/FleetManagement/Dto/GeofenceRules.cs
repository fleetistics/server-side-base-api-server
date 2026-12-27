using System.ComponentModel.DataAnnotations;
using db_model.FleetManagement;
using NetTopologySuite.Geometries;

namespace api_server.FleetManagement
{
	/// <summary>The field rules of a zone, shared by the create and patch bodies.</summary>
	internal static class GeofenceRules
	{
		private const string Radius = "Geometry.RadiusMeters", Center = "Geometry.Center", Points = "Geometry.Points";

		public static IEnumerable<ValidationResult> CheckName(string? name)
		{
			var length = name?.Trim().Length ?? 0;
			if (length == 0) yield return Error("Enter a zone name.", nameof(FleetGeofenceCreateDto.Name));
			else if (length > FleetGeofenceLimits.Name) yield return Error($"Use at most {FleetGeofenceLimits.Name} characters.", nameof(FleetGeofenceCreateDto.Name));
		}

		public static IEnumerable<ValidationResult> CheckType(short? typeId)
		{
			if (typeId is not (>= FleetGeofenceType.Depot and <= FleetGeofenceType.Service)) yield return Error("Choose a type.", nameof(FleetGeofenceCreateDto.TypeId));
		}

		public static IEnumerable<ValidationResult> CheckAlertOn(short? alertOnId)
		{
			if (alertOnId is not (>= FleetGeofenceAlertOn.EnterAndExit and <= FleetGeofenceAlertOn.EnterAlert))
				yield return Error("Choose what to alert on.", nameof(FleetGeofenceCreateDto.AlertOnId));
		}

		public static IEnumerable<ValidationResult> CheckGeometry(GeofenceGeometryDto? geometry)
		{
			if (geometry?.ShapeId == FleetGeofenceShape.Circle)
			{
				if (geometry.Center == null) yield return Error("Set the center on the map.", Center);
				else if (!IsOnMap(geometry.Center)) yield return Error("The center is outside the map.", Center);
				if (geometry.RadiusMeters is not (>= FleetGeofenceLimits.MinRadiusMeters and <= FleetGeofenceLimits.MaxRadiusMeters))
					yield return Error("Use a radius from 10 m (33 ft) to 100 km (62 mi).", Radius);
			}
			else if (geometry?.ShapeId == FleetGeofenceShape.Polygon)
			{
				var problem = PolygonProblem(geometry.Points);
				if (problem != null) yield return Error(problem, Points);
			}
			else
			{
				yield return Error("Draw the zone on the map.", "Geometry.ShapeId");
			}
		}

		public static IEnumerable<ValidationResult> CheckAppliesTo(GeofenceAppliesToDto? appliesTo)
		{
			switch (appliesTo?.KindId)
			{
				case FleetGeofenceAppliesTo.All:
					break;
				case FleetGeofenceAppliesTo.Group:
					if (appliesTo.FleetGroupId == null) yield return Error("Choose a group.", "AppliesTo.FleetGroupId");
					break;
				case FleetGeofenceAppliesTo.Assets:
					var count = appliesTo.AssetIds?.Distinct().Count() ?? 0;
					if (count == 0) yield return Error("Choose at least one asset.", "AppliesTo.AssetIds");
					else if (count > FleetGeofenceLimits.MaxAssets) yield return Error($"Choose at most {FleetGeofenceLimits.MaxAssets} assets.", "AppliesTo.AssetIds");
					break;
				default:
					yield return Error("Choose which assets the zone applies to.", "AppliesTo.KindId");
					break;
			}
		}

		/// <summary>The corners as a closed ring, a repeated point (the closing one included) dropped.</summary>
		public static Coordinate[] Ring(IEnumerable<GeofencePointDto?> points)
		{
			var ring = new List<Coordinate>();
			foreach (var p in points)
			{
				var c = new Coordinate(p!.Longitude, p.Latitude);
				if (ring.Count == 0 || !ring[^1].Equals2D(c)) ring.Add(c);
			}
			if (ring.Count > 1 && ring[0].Equals2D(ring[^1])) ring.RemoveAt(ring.Count - 1);
			if (ring.Count > 0) ring.Add(ring[0].Copy());
			return ring.ToArray();
		}

		private static string? PolygonProblem(List<GeofencePointDto?>? points)
		{
			if (points == null || points.Count < FleetGeofenceLimits.MinPoints) return "Add at least 3 points.";
			if (points.Count > FleetGeofenceLimits.MaxPoints + 1) return $"Use at most {FleetGeofenceLimits.MaxPoints} points.";
			if (points.Any(p => p == null || !IsOnMap(p))) return "A point is outside the map.";
			var ring = Ring(points);
			if (ring.Length - 1 < FleetGeofenceLimits.MinPoints) return "Add at least 3 points.";
			if (ring.Length - 1 > FleetGeofenceLimits.MaxPoints) return $"Use at most {FleetGeofenceLimits.MaxPoints} points.";
			var polygon = new Polygon(new LinearRing(ring));
			if (!polygon.IsValid) return "The edges must not cross.";
			if (polygon.Area <= 0) return "The points must enclose an area.";
			return polygon.EnvelopeInternal.Width >= 180 ? "The zone is too wide." : null;
		}

		// Written so that NaN and infinity fail.
		private static bool IsOnMap(GeofencePointDto p) =>
			Math.Abs(p.Longitude) <= FleetGeofenceLimits.MaxLongitude && Math.Abs(p.Latitude) <= FleetGeofenceLimits.MaxLatitude;

		private static ValidationResult Error(string message, string field) => new(message, [field]);
	}
}
