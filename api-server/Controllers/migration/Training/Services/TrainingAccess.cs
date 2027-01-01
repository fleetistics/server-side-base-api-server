using api_server.Controllers.Menu.Dto;
using api_server.Controllers.Menu.Services;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Training
{
	/// <summary>Who is calling: their company and user (from the token), and whether they are a training admin and/or SiteOwner.</summary>
	public sealed record TrainingCaller(int UserId, int CompanyId, bool IsSiteOwner, bool IsAdmin);

	public interface ITrainingAccess
	{
		Task<TrainingCaller> GetCallerAsync(int userId, int companyId, CancellationToken cancellationToken);

		/// <summary>Is this person a training admin in the company (same rule as for the caller)? Used to pick the courses of someone else's record.</summary>
		Task<bool> IsAdminAsync(int userId, int companyId, CancellationToken cancellationToken);
	}

	/// <summary>
	/// A training admin is a person of a SiteOwner company, or a person whose menu in the company has the training dashboard. Customers control that through clearances,
	/// so no role name is checked here.
	/// </summary>
	public sealed class TrainingAccess : ITrainingAccess
	{
		public const string DashboardRoute = "/support-training/training/dashboard";

		public TrainingAccess(IRepository repository, IMenuService menu)
		{
			mRepository = repository;
			mMenu = menu;
		}

		public async Task<TrainingCaller> GetCallerAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			var siteOwner = await IsSiteOwnerAsync(companyId, cancellationToken);
			return new TrainingCaller(userId, companyId, siteOwner, siteOwner || await MenuHasDashboardAsync(userId, companyId, cancellationToken));
		}

		public async Task<bool> IsAdminAsync(int userId, int companyId, CancellationToken cancellationToken) =>
			await IsSiteOwnerAsync(companyId, cancellationToken) || await MenuHasDashboardAsync(userId, companyId, cancellationToken);

		private async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await mRepository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		private async Task<bool> MenuHasDashboardAsync(int userId, int companyId, CancellationToken cancellationToken) =>
			Contains((await mMenu.GetMyMenuAsync(userId, companyId, cancellationToken)).Items, DashboardRoute);

		private static bool Contains(IEnumerable<MenuItemDto> nodes, string route) =>
			nodes.Any(n => string.Equals(n.Path, route, StringComparison.OrdinalIgnoreCase) || Contains(n.Children, route));

		private readonly IRepository mRepository;
		private readonly IMenuService mMenu;
	}
}
