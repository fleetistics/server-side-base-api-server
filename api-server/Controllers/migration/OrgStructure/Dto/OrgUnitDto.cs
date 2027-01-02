using api_server.FleetManagement;
using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>One unit of the company's organization tree. The company is not part of it (it is always the caller's).</summary>
	public class OrgUnitDto
	{
		public OrgUnitDto() { }

		public OrgUnitDto(OrgUnit model)
		{
			Id = model.Id;
			ParentId = model.ParentId;
			LevelId = model.OrgUnitLevelId;
			Name = model.Name;
			Code = model.Code;
			Location = model.Location;
			Street = model.Street;
			City = model.City;
			State = model.State;
			Zip = model.Zip;
			IsActive = model.IsActive;
			Version = WorkOrderRules.Version(model.LatestUpdate);
		}

		public int Id { get; set; }
		/// <summary>Null only for the root.</summary>
		public int? ParentId { get; set; }
		/// <summary>1 Corporate, 2 Division, 3 Region, 4 Branch (<see cref="OrgUnitLevel"/>). A smaller number is a higher level.</summary>
		public short LevelId { get; set; }
		public string Name { get; set; } = default!;
		public string? Code { get; set; }
		public string? Location { get; set; }
		public string? Street { get; set; }
		public string? City { get; set; }
		public string? State { get; set; }
		public string? Zip { get; set; }
		public bool IsActive { get; set; }
		/// <summary>A unit above the caller's level: only its name and place in the tree are given.</summary>
		public bool IsPathOnly { get; set; }
		/// <summary>Sent back with a draft save, which refuses a level someone else changed meanwhile.</summary>
		public string Version { get; set; } = "";
		/// <summary>The assets on this unit itself, from the same source as HasAssets. Filled by the list; 0 in an answer that did not count.</summary>
		public int AssetCount { get; set; }
		/// <summary>The unit holds at least one asset (step 8): it cannot be deleted and must stay a Branch. Filled by the service; false in an answer that did not look.</summary>
		public bool HasAssets { get; set; }
		/// <summary>The unit is named as From or To in a transfer or loan (step 7), so it cannot be deleted. Filled by the service; false in an answer that did not look.</summary>
		public bool HasTransfers { get; set; }
	}
}
