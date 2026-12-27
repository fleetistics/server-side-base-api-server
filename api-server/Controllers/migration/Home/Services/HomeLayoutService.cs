using api_server.Dashboard;
using db_model.Home;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Home
{
	public interface IHomeLayoutService
	{
		/// <summary>The field errors of a layout; empty when it can be saved.</summary>
		Dictionary<string, string[]> Check(HomeLayoutPutDto request);
		/// <summary>Empty lists when the person saved none.</summary>
		Task<HomeLayoutDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<HomeLayoutDto> SaveAsync(int companyId, int userId, HomeLayoutPutDto request, CancellationToken cancellationToken);
	}

	/// <summary>One row per company and person. The server does not judge whether a section exists.</summary>
	public sealed class HomeLayoutService(IRepository repository, TimeProvider time) : IHomeLayoutService
	{
		public Dictionary<string, string[]> Check(HomeLayoutPutDto request)
		{
			var errors = new Dictionary<string, string[]>();
			foreach (var (field, keys) in new[] { (nameof(request.SectionOrder), request.SectionOrder), (nameof(request.CollapsedSections), request.CollapsedSections) })
				if (DashboardLayoutService.KeyProblem(keys, "section") is { } problem) errors[field] = [problem];
			return errors;
		}

		public async Task<HomeLayoutDto> GetAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var layout = await repository.GetQueryable<UserHomeLayout>(l => l.CompanyId == companyId && l.UserId == userId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			return layout == null ? new HomeLayoutDto() : new HomeLayoutDto { SectionOrder = [.. layout.SectionOrder], CollapsedSections = [.. layout.CollapsedSections] };
		}

		public async Task<HomeLayoutDto> SaveAsync(int companyId, int userId, HomeLayoutPutDto request, CancellationToken cancellationToken)
		{
			var order = request.SectionOrder!.ToArray();
			var collapsed = request.CollapsedSections!.ToArray();
			var now = time.GetUtcNow().UtcDateTime;
			// One statement: the last save wins and two first saves cannot collide.
			await repository.DbContext.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO user_home_layout (""CompanyId"", ""UserId"", ""SectionOrder"", ""CollapsedSections"", ""CreationDate"", ""LatestUpdate"")
VALUES ({companyId}, {userId}, {order}, {collapsed}, {now}, {now})
ON CONFLICT (""CompanyId"", ""UserId"") DO UPDATE SET ""SectionOrder"" = EXCLUDED.""SectionOrder"", ""CollapsedSections"" = EXCLUDED.""CollapsedSections"", ""LatestUpdate"" = EXCLUDED.""LatestUpdate""", cancellationToken);
			return new HomeLayoutDto { SectionOrder = [.. order], CollapsedSections = [.. collapsed] };
		}
	}
}
