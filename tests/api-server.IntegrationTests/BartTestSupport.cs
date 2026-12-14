using api_server.AiBart;
using api_server.AiCore;
using api_server.Controllers.Menu.Dto;
using api_server.Controllers.Menu.Services;

namespace api_server.IntegrationTests;

/// <summary>Shared helpers of the Ask Bart tests: a scripted model, a fixed menu.</summary>
internal static class BartTestSupport
{
	public static MenuItemDto Item(int id, string title, string? path = null, params MenuItemDto[] children) => new()
	{
		Id = id, Title = title, Path = path, DividerBefore = false, DividerAfter = false, CanEdit = false, CanCreate = false, CanDelete = false, Children = [.. children],
	};

	/// <summary>The part of the real menu the tests use: Admin › User Management, Support & Training › Support Cases, Map, Reports › All Reports.</summary>
	public static List<MenuItemDto> FullMenu() =>
	[
		Item(113, "Map", "/map"),
		Item(135, "Support & Training", null, Item(136, "Support Cases", "/support-training/cases"), Item(137, "Training", "/support-training/training")),
		Item(139, "Reports", null, Item(140, "All Reports", "/reports/all")),
		Item(183, "Admin", null, Item(205, "User Management", "/admin/user-management")),
	];

	public static List<MenuItemDto> MenuWithoutAdmin() => FullMenu().Where(i => i.Title != "Admin").ToList();

	public static IReadOnlyList<BartScreen> Screens(IEnumerable<MenuItemDto> menu) => BartScreens.Flatten(menu);

	public sealed class ScriptedModel : IChatModelClient
	{
		private readonly Queue<object> _script;
		public ScriptedModel(params object[] script) => _script = new Queue<object>(script);
		public int Calls { get; private set; }
		public ChatRequest? LastRequest { get; private set; }

		/// <summary>Each scripted item is a reply text (string) or an exception to throw.</summary>
		public Task<ChatReply> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
		{
			Calls++;
			LastRequest = request;
			var next = _script.Count > 0 ? _script.Dequeue() : throw new InvalidOperationException("The model was called more often than the test expected.");
			if (next is Exception ex) throw ex;
			return Task.FromResult(new ChatReply((string)next, [], 1200, 90, "test-model", "stop"));
		}
	}

	public sealed class FixedMenu : IMenuService
	{
		private readonly IReadOnlyList<MenuItemDto> _menu;
		public FixedMenu(IReadOnlyList<MenuItemDto> menu) => _menu = menu;
		public Task<IReadOnlyList<MenuItemDto>> GetMyMenuAsync(int userId, int? companyId, CancellationToken cancellationToken) => Task.FromResult(_menu);
		public Task<IReadOnlyList<string>> GetMyRestrictedPathsAsync(int userId, int? companyId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
	}

	public static string Reply(string answer, string? screen = null, string? target = null, bool help = true, bool escalate = false) =>
		System.Text.Json.JsonSerializer.Serialize(new { answer, screen, target, help, escalate });
}
