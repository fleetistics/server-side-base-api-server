using api_server.Controllers.Roles.Dto;
using api_server.Controllers.Roles.Services;
using db_model.Companies;
using db_model.Companies.refs;
using exs.Database.Commons.Interfaces;
using exs.modelCommons.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.RoleGuards
{
	public interface ICustomerRolesService
	{
		Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken);

		Task<CustomerRoleListDto> ListAsync(int callerCompanyId, CustomerRoleQueryDto query, CancellationToken cancellationToken);

		/// <summary>The rights of a customer's own role; null when there is no such role.</summary>
		Task<RoleMenuPermissionsDto?> GetRightsAsync(int callerCompanyId, int roleId, CancellationToken cancellationToken);
	}

	/// <summary>The roles other companies made themselves, for support. Read only.</summary>
	public sealed class CustomerRolesService(IRepository repository, IRoleMenuPermissionsService permissions) : ICustomerRolesService
	{
		private const int PageSize = 25;

		public async Task<bool> IsSiteOwnerAsync(int companyId, CancellationToken cancellationToken) =>
			await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.PermissionLevelId).FirstOrDefaultAsync(cancellationToken) == CompanyPermissionLevel.SiteOwner;

		private sealed class Row
		{
			public int Id { get; set; }
			public int CompanyId { get; set; }
			public string CompanyName { get; set; } = default!;
			public string Name { get; set; } = default!;
			public string? Description { get; set; }
			public int UserCount { get; set; }
		}

		public async Task<CustomerRoleListDto> ListAsync(int callerCompanyId, CustomerRoleQueryDto query, CancellationToken cancellationToken)
		{
			var memberships = repository.GetQueryable<User2Company>(m => m.StatusId != User2CompanyStatus.Deleted && m.StatusId != User2CompanyStatus.DeletedBySiteAdmin);
			var rows =
				from r in repository.GetQueryable<PermissionRole>(r => r.CompanyId != null && r.CompanyId != callerCompanyId)
				join c in repository.GetQueryable<Company>() on r.CompanyId equals c.Id
				select new Row { Id = r.Id, CompanyId = c.Id, CompanyName = c.Name, Name = r.Name, Description = r.Description, UserCount = memberships.Count(m => m.PermissionRoleId == r.Id) };

			var term = query.Search?.Trim();
			if (!string.IsNullOrEmpty(term))
			{
				// Escaped, so % and _ are ordinary characters.
				var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				rows = rows.Where(r => EF.Functions.ILike(r.CompanyName, pattern, "\\") || EF.Functions.ILike(r.Name, pattern, "\\")
					|| (r.Description != null && EF.Functions.ILike(r.Description, pattern, "\\")));
			}

			var total = await rows.CountAsync(cancellationToken);
			var ordered = (query.Sort, query.Descending) switch
			{
				("role", false) => rows.OrderBy(r => r.Name).ThenBy(r => r.CompanyName),
				("role", true) => rows.OrderByDescending(r => r.Name).ThenBy(r => r.CompanyName),
				("users", false) => rows.OrderBy(r => r.UserCount).ThenBy(r => r.CompanyName),
				("users", true) => rows.OrderByDescending(r => r.UserCount).ThenBy(r => r.CompanyName),
				(_, true) => rows.OrderByDescending(r => r.CompanyName).ThenBy(r => r.Name),
				_ => rows.OrderBy(r => r.CompanyName).ThenBy(r => r.Name),
			};
			var page = Math.Max(1, query.Page);
			var items = await ordered.ThenBy(r => r.Id).Skip((page - 1) * PageSize).Take(PageSize).AsNoTracking().ToListAsync(cancellationToken);

			return new CustomerRoleListDto
			{
				Items = items.Select(r => new CustomerRoleDto { Id = r.Id, CompanyId = r.CompanyId, CompanyName = r.CompanyName, Name = r.Name, Description = r.Description, UserCount = r.UserCount }).ToList(),
				TotalMatching = total,
				Page = page,
				PageSize = PageSize,
			};
		}

		public async Task<RoleMenuPermissionsDto?> GetRightsAsync(int callerCompanyId, int roleId, CancellationToken cancellationToken)
		{
			var companyId = await repository.GetQueryable<PermissionRole>(r => r.Id == roleId && r.CompanyId != null && r.CompanyId != callerCompanyId)
				.AsNoTracking().Select(r => r.CompanyId).FirstOrDefaultAsync(cancellationToken);
			return companyId is int company ? await permissions.GetAsync(company, roleId, cancellationToken) : null;
		}
	}
}
