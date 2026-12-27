using db_model.Companies;

namespace db_model.FleetManagement
{
	/// <summary>A named, coloured group of a company's assets (Fleet ▸ Groups). A group has no history of its own and is physically deleted.</summary>
	public class FleetGroup
	{
		public int Id { get; set; }

		/// <summary>The owning company. Every query filters by it.</summary>
		public int CompanyId { get; set; }

		public string Name { get; set; } = default!;
		public string? Description { get; set; }

		/// <summary>One of <see cref="FleetGroupColors"/>. A display value only, so there is no ref table.</summary>
		public string Color { get; set; } = default!;

		public DateTime LatestUpdate { get; set; }

		public Company? Company { get; set; }
	}
}
