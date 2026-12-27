using db_model.Companies;
using NetTopologySuite.Geometries;

namespace db_model.FleetManagement
{
	/// <summary>A zone of a company. A circle has <see cref="Center"/> and <see cref="RadiusMeters"/>, a polygon has <see cref="Area"/>. Deleted physically; its events stay.</summary>
	public class FleetGeofence
	{
		public int Id { get; set; }
		public int CompanyId { get; set; }
		public Company? Company { get; set; }
		public required string Name { get; set; }
		/// <summary><see cref="FleetGeofenceType"/>.</summary>
		public short TypeId { get; set; }
		/// <summary><see cref="FleetGeofenceShape"/>.</summary>
		public short ShapeId { get; set; }
		public Point? Center { get; set; }
		public double? RadiusMeters { get; set; }
		public Polygon? Area { get; set; }
		/// <summary><see cref="FleetGeofenceAlertOn"/>.</summary>
		public short AlertOnId { get; set; }
		/// <summary><see cref="FleetGeofenceAppliesTo"/>.</summary>
		public short AppliesToId { get; set; }
		/// <summary>With AppliesTo = Group. Null there once the group is deleted: the zone then applies to no asset.</summary>
		public int? FleetGroupId { get; set; }
		public bool IsActive { get; set; }
		public DateTime CreationDate { get; set; }
		public DateTime LatestUpdate { get; set; }
	}
}
