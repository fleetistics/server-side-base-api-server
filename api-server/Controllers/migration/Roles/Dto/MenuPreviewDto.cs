using api_server.Controllers.Menu.Dto;

namespace api_server.RoleGuards
{
	public class MenuPreviewDto
	{
		public required int RoleId { get; set; }

		public required string RoleName { get; set; }

		/// <summary>The menu as a tree, as GET /api/menu/my gives it to a user with this role.</summary>
		public required List<MenuItemDto> Items { get; set; }
	}
}
