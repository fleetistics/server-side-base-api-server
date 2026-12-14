using db_model.MapIcons;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	/// <summary>The answer to a config request: unchanged since the version the client holds, or the configuration.</summary>
	public sealed record MapIconConfigResult(string Version, MapIconConfigDto? Config)
	{
		public bool NotModified => Config == null;
	}

	public interface IMapIconConfigService
	{
		/// <summary>
		/// The effective icon configuration of <paramref name="companyId"/>. The caller must be an Active user of that company
		/// (<c>NotAllowed</c> otherwise; the token's company claim alone is not enough). When <paramref name="knownVersion"/> equals the
		/// current version nothing else is read and the result is <see cref="MapIconConfigResult.NotModified"/>.
		/// </summary>
		Task<MapIconResult<MapIconConfigResult>> GetAsync(int userId, int companyId, string? knownVersion, CancellationToken cancellationToken);
	}

	/// <summary>
	/// Serves companyMapIcons_spec.md section 6.1. The version is read before the rows, so a write that lands in between leaves the client
	/// with rows newer than the version it holds: the next version check differs and it fetches again, never the other way round.
	/// </summary>
	public sealed class MapIconConfigService : IMapIconConfigService
	{
		private readonly IRepository mRepository;
		private readonly MapIconFileUrls mUrls;

		public MapIconConfigService(IRepository repository, MapIconFileUrls urls)
		{
			mRepository = repository;
			mUrls = urls;
		}

		public async Task<MapIconResult<MapIconConfigResult>> GetAsync(int userId, int companyId, string? knownVersion, CancellationToken cancellationToken)
		{
			var member = await mRepository.GetQueryable<User>(u => u.Id == userId && u.CompanyId == companyId && u.StatusId == UserStatus.Active).AnyAsync(cancellationToken);
			if (!member)
			{
				return MapIconResult<MapIconConfigResult>.Fail(MapIconOutcome.NotAllowed);
			}

			var version = await MapIconConfigVersions.GetAsync(mRepository.DbContext, companyId, cancellationToken);
			if (knownVersion != null && knownVersion == version)
			{
				return MapIconResult<MapIconConfigResult>.Ok(new MapIconConfigResult(version, null));
			}

			var rows = await mRepository.GetQueryable<MapIconAssignment>(a => a.CompanyId == null || a.CompanyId == companyId).AsNoTracking().ToListAsync(cancellationToken);
			var iconIds = rows.Select(r => r.IconId).Distinct().ToList();
			var files = (await mRepository.GetQueryable<MapIconFile>(f => iconIds.Contains(f.IconId)).AsNoTracking().ToListAsync(cancellationToken))
				.ToDictionary(f => (f.IconId, f.ColorId));
			var categories = await mRepository.GetQueryable<MapIconCategory>().AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
			var kinds = await mRepository.GetQueryable<MapIconKind>().AsNoTracking().ToDictionaryAsync(k => k.Id, k => k.Key, cancellationToken);
			var states = await mRepository.GetQueryable<MapIconState>().AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Key, cancellationToken);
			var colors = await mRepository.GetQueryable<MapIconColor>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Key, cancellationToken);
			var categoryKeys = categories.ToDictionary(c => c.Id, c => c.Key);

			var config = new MapIconConfigDto
			{
				ConfigVersion = version,
				// Only the categories the map draws; the library-only ones (no size) have no rows to draw.
				Categories = categories.Where(c => c.IconSize != null)
					.Select(c => new MapIconConfigCategoryDto { Key = c.Key, IconSize = c.IconSize!.Value, AnchorX = c.AnchorX ?? 0.5, AnchorY = c.AnchorY ?? 0.5 }).ToList(),
				// A row whose file is missing cannot be drawn, so it is left out and the chain falls through to the next row.
				Rows = rows.Where(r => files.ContainsKey((r.IconId, r.ColorId)))
					.OrderBy(r => r.CompanyId == null).ThenBy(r => r.CategoryId).ThenBy(r => r.KindId).ThenBy(r => r.StateId)
					.Select(r =>
					{
						var file = files[(r.IconId, r.ColorId)];
						return new MapIconConfigRowDto
						{
							Scope = r.CompanyId == null ? MapIconAssignmentService.PlatformScope : MapIconAssignmentService.CompanyScope,
							Category = categoryKeys[r.CategoryId],
							Kind = r.KindId == null ? null : kinds[r.KindId.Value],
							State = r.StateId == null ? null : states[r.StateId.Value],
							IconId = r.IconId,
							ColorKey = colors[r.ColorId],
							FileUrl = mUrls.Absolute(file.FileKey) ?? "",
							FileVersion = file.Version,
						};
					}).ToList(),
			};
			return MapIconResult<MapIconConfigResult>.Ok(new MapIconConfigResult(version, config));
		}
	}
}
