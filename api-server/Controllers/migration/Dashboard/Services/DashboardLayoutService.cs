using System.Text.RegularExpressions;
using db_model.Dashboard;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Dashboard
{
	public interface IDashboardLayoutService
	{
		bool Known(string dashboard);
		/// <summary>The field errors of a layout; empty when it can be saved.</summary>
		Dictionary<string, string[]> Check(DashboardLayoutPutDto request);
		Task<List<DashboardLayoutDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<DashboardLayoutDto> SaveAsync(int companyId, int userId, string dashboard, DashboardLayoutPutDto request, CancellationToken cancellationToken);
		Task ResetAsync(int companyId, int userId, string dashboard, CancellationToken cancellationToken);
	}

	/// <summary>One row per company, person and dashboard. The server does not judge whether a widget exists.</summary>
	public sealed partial class DashboardLayoutService(IRepository repository, TimeProvider time) : IDashboardLayoutService
	{
		[GeneratedRegex("^[a-z0-9-]+$")]
		private static partial Regex WidgetPattern();

		public bool Known(string dashboard) => DashboardLimits.Keys.Contains(dashboard);

		public Dictionary<string, string[]> Check(DashboardLayoutPutDto request)
		{
			var errors = new Dictionary<string, string[]>();
			foreach (var (field, keys) in new[] { (nameof(request.WidgetOrder), request.WidgetOrder), (nameof(request.HiddenWidgets), request.HiddenWidgets) })
			{
				var problem = KeyProblem(keys, "widget");
				if (problem != null) errors[field] = [problem];
			}
			return errors;
		}

		/// <summary>Why a list of keys of a saved layout is refused, or null. Home's layout uses the same checks.</summary>
		internal static string? KeyProblem(List<string>? keys, string noun) => keys == null ? "The list is required."
			: keys.Count > DashboardLimits.Widgets ? $"At most {DashboardLimits.Widgets} {noun}s."
			: keys.Any(k => k == null || k.Length > DashboardLimits.Key || !WidgetPattern().IsMatch(k)) ? $"A {noun} key has 1 to {DashboardLimits.Key} characters of a-z, 0-9 and -."
			: keys.Distinct().Count() != keys.Count ? $"A {noun} is named twice."
			: null;

		public async Task<List<DashboardLayoutDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			(await repository.GetQueryable<UserDashboardLayout>(l => l.CompanyId == companyId && l.UserId == userId).AsNoTracking().OrderBy(l => l.DashboardKey).ToListAsync(cancellationToken))
				.Select(l => new DashboardLayoutDto { Dashboard = l.DashboardKey, WidgetOrder = [.. l.WidgetOrder], HiddenWidgets = [.. l.HiddenWidgets] }).ToList();

		public async Task<DashboardLayoutDto> SaveAsync(int companyId, int userId, string dashboard, DashboardLayoutPutDto request, CancellationToken cancellationToken)
		{
			var order = request.WidgetOrder!.ToArray();
			var hidden = request.HiddenWidgets!.ToArray();
			var now = time.GetUtcNow().UtcDateTime;
			// One statement: the last save wins and two first saves cannot collide.
			await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO user_dashboard_layout (""CompanyId"", ""UserId"", ""DashboardKey"", ""WidgetOrder"", ""HiddenWidgets"", ""CreationDate"", ""LatestUpdate"")
VALUES ({companyId}, {userId}, {dashboard}, {order}, {hidden}, {now}, {now})
ON CONFLICT (""CompanyId"", ""UserId"", ""DashboardKey"") DO UPDATE SET ""WidgetOrder"" = EXCLUDED.""WidgetOrder"", ""HiddenWidgets"" = EXCLUDED.""HiddenWidgets"", ""LatestUpdate"" = EXCLUDED.""LatestUpdate""", cancellationToken);
			return new DashboardLayoutDto { Dashboard = dashboard, WidgetOrder = [.. order], HiddenWidgets = [.. hidden] };
		}

		public Task ResetAsync(int companyId, int userId, string dashboard, CancellationToken cancellationToken) =>
			repository.GetQueryable<UserDashboardLayout>(l => l.CompanyId == companyId && l.UserId == userId && l.DashboardKey == dashboard).ExecuteDeleteAsync(cancellationToken);
	}
}
