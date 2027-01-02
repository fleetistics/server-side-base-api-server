using System.ComponentModel.DataAnnotations;

namespace api_server.OrgStructure
{
	/// <summary>What the caller may do with the organization, and the state of the switch "Limit people to their level".</summary>
	public class OrgAccessDto
	{
		/// <summary>May change units, assignments and the switch.</summary>
		public bool CanChange { get; set; }
		/// <summary>The switch.</summary>
		public bool LimitToLevel { get; set; }
		/// <summary>The caller sees only their level and below.</summary>
		public bool IsLimited { get; set; }
		/// <summary>People with no level, who see everything. Given while the switch is on to those who may change it.</summary>
		public int? NoLevelCount { get; set; }
	}

	public class OrgLimitPersonDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = "";
		/// <summary>The main unit with its level, such as "Tampa (Branch)". Null for a person without a level.</summary>
		public string? Level { get; set; }
	}

	/// <summary>What turning the switch on changes. The three counts are sent back with the save.</summary>
	public class OrgLimitPreviewDto
	{
		public int LimitedCount { get; set; }
		public int NoLevelCount { get; set; }
		/// <summary>Assets without a unit: seen only by people who are not limited.</summary>
		public int NoPlaceCount { get; set; }
		/// <summary>One page of the asked list.</summary>
		public required List<OrgLimitPersonDto> People { get; set; }
		public int Total { get; set; }
		public int PageSize { get; set; }
	}

	public class OrgLimitSaveDto
	{
		[Required]
		public bool? LimitToLevel { get; set; }
		/// <summary>The counts of the preview the person agreed to; checked when turning on.</summary>
		public int LimitedCount { get; set; }
		public int NoLevelCount { get; set; }
		public int NoPlaceCount { get; set; }
	}
}
