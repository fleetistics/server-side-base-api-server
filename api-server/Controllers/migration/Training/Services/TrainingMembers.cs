using db_model.Companies;
using db_model.Companies.refs;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Training
{
	/// <summary>A person who belongs to a company: <c>Role</c> is their role name in that company.</summary>
	public sealed record TrainingMember(int UserId, string Name, string? Email, string Role);

	internal static class TrainingMembers
	{
		/// <summary>The members of a company: <c>User2Company</c> rows that are active, or active with the person switched to another company (as the AI access check does).</summary>
		public static async Task<List<TrainingMember>> ListAsync(IRepository repository, int companyId, CancellationToken cancellationToken)
		{
			var rows = await (
				from m in repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
				join u in repository.GetQueryable<User>().AsNoTracking() on m.UserId equals u.Id
				join r in repository.GetQueryable<PermissionRole>().AsNoTracking() on m.PermissionRoleId equals r.Id
				select new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email, Role = r.Name }).ToListAsync(cancellationToken);
			return rows.Select(r => new TrainingMember(r.Id, NameOf(r.DisplayName, r.FirstName, r.LastName), r.Email, r.Role)).ToList();
		}

		/// <summary>The display name, else first and last name.</summary>
		public static string NameOf(string? displayName, string? firstName, string? lastName) =>
			!string.IsNullOrWhiteSpace(displayName) ? displayName.Trim() : $"{firstName} {lastName}".Trim();
	}
}
