using db_model.MapIcons;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	/// <summary>
	/// The version counters clients compare to know whether their icon configuration is current (<c>map_icon_config_version</c>, one row per
	/// scope: null company = the platform). A write that changes what a company would draw bumps the right row in the same transaction as
	/// the write itself.
	/// </summary>
	public static class MapIconConfigVersions
	{
		/// <summary>
		/// The version a company sees as <c>{platform}.{company}</c>; a scope with no row counts as 0. Not an increment, so it needs no transaction.
		/// </summary>
		public static async Task<string> GetAsync(DbContext db, int companyId, CancellationToken cancellationToken)
		{
			var rows = await db.Set<MapIconConfigVersion>()
				.Where(v => v.CompanyId == null || v.CompanyId == companyId)
				.AsNoTracking()
				.Select(v => new { v.CompanyId, v.Version })
				.ToListAsync(cancellationToken);
			var platform = rows.FirstOrDefault(r => r.CompanyId == null)?.Version ?? 0;
			var company = rows.FirstOrDefault(r => r.CompanyId != null)?.Version ?? 0;
			return $"{platform}.{company}";
		}

		/// <summary>
		/// Adds one to the version of <paramref name="companyId"/> (null = platform), creating the row at 1 when there is none. The increment is
		/// one SQL statement, so two writers at once both count. Must run inside the caller's transaction.
		/// </summary>
		public static async Task BumpAsync(DbContext db, int? companyId, CancellationToken cancellationToken)
		{
			var versions = db.Set<MapIconConfigVersion>();
			var updated = await versions
				.Where(v => v.CompanyId == companyId)
				.ExecuteUpdateAsync(s => s.SetProperty(v => v.Version, v => v.Version + 1), cancellationToken);
			if (updated == 0)
			{
				versions.Add(new MapIconConfigVersion { CompanyId = companyId, Version = 1 });
				await db.SaveChangesAsync(cancellationToken);
			}
		}
	}
}
