namespace api_server.DesignComponents
{
	/// <summary>The values of DesignRouteDto.ParentMenuState.</summary>
	public static class DesignParentMenuState
	{
		public const int HasParent = 1;
		public const int TopLevel = 2;
		public const int NotInMenu = 3;
	}

	/// <summary>A route of a design.</summary>
	public class DesignRouteDto
	{
		public required int Id { get; set; }

		public required string RouteKey { get; set; }

		/// <summary>Null when the design has no component with the route's component name.</summary>
		public int? ComponentId { get; set; }

		public required string ComponentName { get; set; }

		/// <summary>The route parameters as imported (JSON text).</summary>
		public string? RouteJsonParameters { get; set; }

		/// <summary>The portal pages the route was migrated to, by path; empty when there is none.</summary>
		public required IReadOnlyList<DesignRoutePageDto> Pages { get; set; }

		public int? AreaId { get; set; }

		public string? AreaName { get; set; }

		public int? MigrationStage { get; set; }

		/// <summary>The route status (EAidComponentStatus).</summary>
		public required int StatusId { get; set; }

		/// <summary>The status of the component; null when there is no component.</summary>
		public int? ComponentStatusId { get; set; }

		/// <summary>Routes, this one included, of the same design with the same component name; 0 without a component.</summary>
		public required int ComponentRouteCount { get; set; }

		/// <summary>Where the route is in the design's menu: 1 it has a parent, 2 top level, 3 not in the menu.</summary>
		public required int ParentMenuState { get; set; }

		/// <summary>The labels of the parent menu items from the top, joined with " / "; null unless ParentMenuState is 1.</summary>
		public string? ParentMenu { get; set; }

		/// <summary>The date of the newest design update of the route or its component; null when there is none.</summary>
		public DateTime? DesignUpdatedAt { get; set; }

		/// <summary>The date of the newest work item, not cancelled, of the linked pages; null when there is none.</summary>
		public DateTime? MigratedAt { get; set; }

		/// <summary>Both dates are present and the design update is the later one.</summary>
		public required bool IsDesignUpdatedAfterMigration { get; set; }
	}
}
