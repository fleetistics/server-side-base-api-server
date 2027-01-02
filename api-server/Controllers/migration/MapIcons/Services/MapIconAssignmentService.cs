using System.Text.Json;
using db_model.MapIcons;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	public interface IMapIconAssignmentService
	{
		/// <summary>
		/// The assignments of one scope, ordered by category, kind, state. <c>platform</c> is for portal owners, <c>company</c> for an Active
		/// member of <paramref name="companyId"/>; anything else is <c>NotAllowed</c>. An unknown scope is <c>Invalid</c>.
		/// </summary>
		Task<MapIconResult<List<MapIconAssignmentDto>>> ListAsync(int userId, int companyId, string scope, CancellationToken cancellationToken);

		/// <summary>
		/// Sets the icon and colour of a slot: creates the row, or changes the one the slot already has, in the caller's scope. Choosing what the
		/// slot already has changes nothing (no log row, no version bump). <c>Invalid</c> (with the field) for an unknown category, kind, state,
		/// colour or icon, a kind or state of another category, a Hidden icon, or an icon without a file in that colour.
		/// </summary>
		Task<MapIconResult<MapIconAssignmentDto>> SetAsync(int userId, int companyId, MapIconAssignmentSetRequest request, CancellationToken cancellationToken);

		/// <summary>
		/// Deletes an assignment (for a company: "reset to default"). A platform row needs a portal owner (<c>NotAllowed</c> otherwise); another
		/// company's row is <c>NotFound</c>, as if it did not exist.
		/// </summary>
		Task<MapIconResult<int>> DeleteAsync(int userId, int companyId, int assignmentId, CancellationToken cancellationToken);

		/// <summary>
		/// Deletes every assignment of the caller's company in one transaction ("reset all"): one log row per slot, as the single reset, and one
		/// version bump. Returns how many there were; none is not an error and bumps nothing. Platform rows are never touched.
		/// </summary>
		Task<MapIconResult<int>> ResetCompanyAsync(int userId, int companyId, CancellationToken cancellationToken);

		/// <summary>Runs the resolution chain for the caller's company and says what the map would draw. The caller must be an Active member.</summary>
		Task<MapIconResult<MapIconResolveResponseData>> ResolveAsync(int userId, int companyId, string category, string? kind, string? state, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The icon assignments (companyMapIcons_spec.md sections 5 and 6.5). A company's own rows are written by any Active member of the company:
	/// like the other company screens, there is no role check on the endpoint (a decision recorded in the spec). The platform's rows are the
	/// portal owner's.
	/// </summary>
	public sealed class MapIconAssignmentService : IMapIconAssignmentService
	{
		public const string PlatformScope = "platform";
		public const string CompanyScope = "company";

		private readonly IRepository mRepository;
		private readonly IMapIconPortalOwner mOwner;
		private readonly MapIconFileUrls mUrls;
		private readonly TimeProvider mTime;

		public MapIconAssignmentService(IRepository repository, IMapIconPortalOwner owner, MapIconFileUrls urls, TimeProvider time)
		{
			mRepository = repository;
			mOwner = owner;
			mUrls = urls;
			mTime = time;
		}

		public async Task<MapIconResult<List<MapIconAssignmentDto>>> ListAsync(int userId, int companyId, string scope, CancellationToken cancellationToken)
		{
			if (scope != PlatformScope && scope != CompanyScope)
			{
				return MapIconResult<List<MapIconAssignmentDto>>.Fields(new Dictionary<string, string[]> { ["scope"] = ["Scope must be platform or company."] });
			}
			if (!await MayAsync(userId, companyId, scope, cancellationToken))
			{
				return MapIconResult<List<MapIconAssignmentDto>>.Fail(MapIconOutcome.NotAllowed);
			}
			var targetCompany = scope == CompanyScope ? (int?)companyId : null;
			var rows = await mRepository.GetQueryable<MapIconAssignment>(a => a.CompanyId == targetCompany).AsNoTracking()
				.OrderBy(a => a.CategoryId).ThenBy(a => a.KindId).ThenBy(a => a.StateId).ToListAsync(cancellationToken);
			return MapIconResult<List<MapIconAssignmentDto>>.Ok(await ToDtosAsync(rows, cancellationToken));
		}

		public async Task<MapIconResult<MapIconAssignmentDto>> SetAsync(int userId, int companyId, MapIconAssignmentSetRequest request, CancellationToken cancellationToken)
		{
			var scope = request.Scope.Trim().ToLowerInvariant();
			if (scope != PlatformScope && scope != CompanyScope)
			{
				return Invalid(nameof(request.Scope), "Scope must be platform or company.");
			}
			if (!await MayAsync(userId, companyId, scope, cancellationToken))
			{
				return MapIconResult<MapIconAssignmentDto>.Fail(MapIconOutcome.NotAllowed);
			}

			var catalog = await LoadCatalogAsync(cancellationToken);
			var category = catalog.Categories.FirstOrDefault(c => c.Key == request.Category.Trim().ToLowerInvariant());
			if (category == null)
			{
				return Invalid(nameof(request.Category), "There is no such category.");
			}
			if (category.IconSize == null)
			{
				// Road, HOS & other and Map controls & app only group the library; the map draws nothing for them.
				return Invalid(nameof(request.Category), "The map does not draw this category, so it takes no icon assignments.");
			}
			MapIconKind? kind = null;
			if (!string.IsNullOrWhiteSpace(request.Kind))
			{
				kind = catalog.Kinds.FirstOrDefault(k => k.Key == request.Kind.Trim().ToLowerInvariant() && k.CategoryId == category.Id);
				if (kind == null)
				{
					return Invalid(nameof(request.Kind), "There is no such kind in this category.");
				}
			}
			MapIconState? state = null;
			if (!string.IsNullOrWhiteSpace(request.State))
			{
				state = catalog.States.FirstOrDefault(s => s.Key == request.State.Trim().ToLowerInvariant() && s.CategoryId == category.Id);
				if (state == null)
				{
					return Invalid(nameof(request.State), "There is no such state in this category.");
				}
			}
			var color = catalog.Colors.FirstOrDefault(c => c.Key == request.ColorKey.Trim().ToLowerInvariant());
			if (color == null)
			{
				return Invalid(nameof(request.ColorKey), "There is no such colour.");
			}
			var icon = await mRepository.GetQueryable<MapIcon>(i => i.Id == request.IconId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (icon == null)
			{
				return Invalid(nameof(request.IconId), "There is no such icon.");
			}
			if (icon.StatusId != MapIconStatus.Active)
			{
				return Invalid(nameof(request.IconId), "This icon is hidden and cannot be chosen.");
			}
			if (!await mRepository.GetQueryable<MapIconFile>(f => f.IconId == icon.Id && f.ColorId == color.Id).AnyAsync(cancellationToken))
			{
				return Invalid(nameof(request.ColorKey), "This icon has no file in that colour.");
			}

			var targetCompany = scope == CompanyScope ? (int?)companyId : null;
			var kindId = kind?.Id;
			var stateId = state?.Id;
			var now = mTime.GetUtcNow().UtcDateTime;
			MapIconResult<int> done;
			try
			{
				done = await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					var row = await mRepository.GetQueryable<MapIconAssignment>(a => a.CompanyId == targetCompany && a.CategoryId == category.Id && a.KindId == kindId && a.StateId == stateId)
						.FirstOrDefaultAsync(token);
					if (row != null && row.IconId == icon.Id && row.ColorId == color.Id)
					{
						return MapIconResult<int>.Ok(row.Id);   // already what was asked: nothing to write, nothing to bump
					}
					var before = row == null ? null : new { row.IconId, row.ColorId };
					if (row == null)
					{
						row = new MapIconAssignment { CompanyId = targetCompany, CategoryId = category.Id, KindId = kindId, StateId = stateId };
						mRepository.Create(row);
					}
					row.IconId = icon.Id;
					row.ColorId = color.Id;
					row.UpdatedByUserId = userId;
					await mRepository.SaveAsync(token);   // gives a new row its id

					mRepository.Create(new MapIconChangeLog
					{
						CreationDate = now,
						UserId = userId,
						CompanyId = targetCompany,
						ActionId = MapIconChangeAction.AssignmentSet,
						IconId = icon.Id,
						ColorId = color.Id,
						AssignmentId = row.Id,
						Details = JsonSerializer.Serialize(new { category = category.Key, kind = kind?.Key, state = state?.Key, before }),
					});
					await mRepository.SaveAsync(token);
					await MapIconConfigVersions.BumpAsync(mRepository.DbContext, targetCompany, token);
					return MapIconResult<int>.Ok(row.Id);
				}, cancellationToken);
			}
			catch (DbUpdateException)
			{
				// The slot index refused a row: the same slot was created at the same moment. Nothing was kept.
				return MapIconResult<MapIconAssignmentDto>.Fail(MapIconOutcome.Conflict);
			}

			var saved = await mRepository.GetQueryable<MapIconAssignment>(a => a.Id == done.Value).AsNoTracking().SingleAsync(cancellationToken);
			return MapIconResult<MapIconAssignmentDto>.Ok((await ToDtosAsync([saved], cancellationToken))[0]);
		}

		public async Task<MapIconResult<int>> DeleteAsync(int userId, int companyId, int assignmentId, CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			try
			{
				return await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					var row = await mRepository.GetQueryable<MapIconAssignment>(a => a.Id == assignmentId).FirstOrDefaultAsync(token);
					// Another company's row does not exist as far as the caller is concerned.
					if (row == null || (row.CompanyId != null && row.CompanyId != companyId))
					{
						return MapIconResult<int>.Fail(MapIconOutcome.NotFound);
					}
					var scope = row.CompanyId == null ? PlatformScope : CompanyScope;
					if (!await MayAsync(userId, companyId, scope, token))
					{
						return MapIconResult<int>.Fail(MapIconOutcome.NotAllowed);
					}

					var targetCompany = row.CompanyId;
					mRepository.Create(ResetLog(row, userId, now));
					mRepository.Delete(row);
					await mRepository.SaveAsync(token);
					await MapIconConfigVersions.BumpAsync(mRepository.DbContext, targetCompany, token);
					return MapIconResult<int>.Ok(assignmentId);
				}, cancellationToken);
			}
			catch (DbUpdateException)
			{
				return MapIconResult<int>.Fail(MapIconOutcome.Conflict);
			}
		}

		public async Task<MapIconResult<int>> ResetCompanyAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			if (!await MayAsync(userId, companyId, CompanyScope, cancellationToken))
			{
				return MapIconResult<int>.Fail(MapIconOutcome.NotAllowed);
			}
			var now = mTime.GetUtcNow().UtcDateTime;
			try
			{
				return await MapIconTransaction.RunAsync(mRepository.DbContext, async token =>
				{
					var rows = await mRepository.GetQueryable<MapIconAssignment>(a => a.CompanyId == companyId).ToListAsync(token);
					if (rows.Count == 0)
					{
						return MapIconResult<int>.Ok(0);
					}
					foreach (var row in rows)
					{
						mRepository.Create(ResetLog(row, userId, now));
						mRepository.Delete(row);
					}
					await mRepository.SaveAsync(token);
					await MapIconConfigVersions.BumpAsync(mRepository.DbContext, companyId, token);
					return MapIconResult<int>.Ok(rows.Count);
				}, cancellationToken);
			}
			catch (DbUpdateException)
			{
				return MapIconResult<int>.Fail(MapIconOutcome.Conflict);
			}
		}

		public async Task<MapIconResult<MapIconResolveResponseData>> ResolveAsync(int userId, int companyId, string category, string? kind, string? state, CancellationToken cancellationToken)
		{
			if (!await MayAsync(userId, companyId, CompanyScope, cancellationToken))
			{
				return MapIconResult<MapIconResolveResponseData>.Fail(MapIconOutcome.NotAllowed);
			}
			var catalog = await LoadCatalogAsync(cancellationToken);
			var cat = catalog.Categories.FirstOrDefault(c => c.Key == (category ?? "").Trim().ToLowerInvariant());
			if (cat == null)
			{
				return MapIconResult<MapIconResolveResponseData>.Fields(new Dictionary<string, string[]> { ["category"] = ["There is no such category."] });
			}
			// An unknown kind or state is not an error here: the map asks about things it has met (a kind it does not know yet resolves like "no kind").
			short? kindId = catalog.Kinds.FirstOrDefault(k => k.CategoryId == cat.Id && k.Key == (kind ?? "").Trim().ToLowerInvariant())?.Id;
			short? stateId = catalog.States.FirstOrDefault(s => s.CategoryId == cat.Id && s.Key == (state ?? "").Trim().ToLowerInvariant())?.Id;

			var rows = await mRepository.GetQueryable<MapIconAssignment>(a => a.CategoryId == cat.Id && (a.CompanyId == null || a.CompanyId == companyId)).AsNoTracking().ToListAsync(cancellationToken);
			var hit = MapIconResolver.Resolve(rows.Select(r => new MapIconSlotRow(r.Id, r.CompanyId, r.CategoryId, r.KindId, r.StateId)), companyId, cat.Id, kindId, stateId);
			if (hit == null)
			{
				return MapIconResult<MapIconResolveResponseData>.Ok(new MapIconResolveResponseData { Found = false });
			}
			var row = rows.Single(r => r.Id == hit.Row.Id);
			return MapIconResult<MapIconResolveResponseData>.Ok(new MapIconResolveResponseData
			{
				Found = true,
				Step = hit.Step,
				Assignment = (await ToDtosAsync([row], cancellationToken))[0],
			});
		}

		// ---- helpers ------------------------------------------------------------------------------------------------------------

		private static MapIconChangeLog ResetLog(MapIconAssignment row, int userId, DateTime now) => new()
		{
			CreationDate = now,
			UserId = userId,
			CompanyId = row.CompanyId,
			ActionId = MapIconChangeAction.AssignmentReset,
			IconId = row.IconId,
			ColorId = row.ColorId,
			// The row goes away, so the log keeps its slot in the details rather than a dangling AssignmentId.
			Details = JsonSerializer.Serialize(new { row.CategoryId, row.KindId, row.StateId }),
		};

		private static MapIconResult<MapIconAssignmentDto> Invalid(string field, string message) =>
			MapIconResult<MapIconAssignmentDto>.Fields(new Dictionary<string, string[]> { [field] = [message] });

		/// <summary>The platform's rows are the portal owner's; a company's rows are any Active member's of that company.</summary>
		private async Task<bool> MayAsync(int userId, int companyId, string scope, CancellationToken cancellationToken)
		{
			if (scope == PlatformScope)
			{
				return mOwner.IsPortalOwner(userId);
			}
			// The token's company claim alone is not enough: the user must really be an Active user of that company now.
			return await mRepository.GetQueryable<User>(u => u.Id == userId && u.CompanyId == companyId && u.StatusId == UserStatus.Active).AnyAsync(cancellationToken);
		}

		private sealed record Catalog(List<MapIconCategory> Categories, List<MapIconKind> Kinds, List<MapIconState> States, List<MapIconColor> Colors);

		private async Task<Catalog> LoadCatalogAsync(CancellationToken cancellationToken) => new(
			await mRepository.GetQueryable<MapIconCategory>().AsNoTracking().ToListAsync(cancellationToken),
			await mRepository.GetQueryable<MapIconKind>().AsNoTracking().ToListAsync(cancellationToken),
			await mRepository.GetQueryable<MapIconState>().AsNoTracking().ToListAsync(cancellationToken),
			await mRepository.GetQueryable<MapIconColor>().AsNoTracking().ToListAsync(cancellationToken));

		private async Task<List<MapIconAssignmentDto>> ToDtosAsync(List<MapIconAssignment> rows, CancellationToken cancellationToken)
		{
			if (rows.Count == 0)
			{
				return [];
			}
			var catalog = await LoadCatalogAsync(cancellationToken);
			var iconIds = rows.Select(r => r.IconId).Distinct().ToList();
			var icons = await mRepository.GetQueryable<MapIcon>(i => iconIds.Contains(i.Id)).AsNoTracking().ToDictionaryAsync(i => i.Id, cancellationToken);
			var files = (await mRepository.GetQueryable<MapIconFile>(f => iconIds.Contains(f.IconId)).AsNoTracking().ToListAsync(cancellationToken))
				.ToDictionary(f => (f.IconId, f.ColorId), f => f.FileKey);
			return rows.Select(r => new MapIconAssignmentDto
			{
				Id = r.Id,
				Scope = r.CompanyId == null ? PlatformScope : CompanyScope,
				CategoryId = r.CategoryId,
				CategoryKey = catalog.Categories.First(c => c.Id == r.CategoryId).Key,
				KindId = r.KindId,
				KindKey = r.KindId == null ? null : catalog.Kinds.First(k => k.Id == r.KindId).Key,
				StateId = r.StateId,
				StateKey = r.StateId == null ? null : catalog.States.First(s => s.Id == r.StateId).Key,
				IconId = r.IconId,
				IconCode = icons[r.IconId].Code,
				IconName = icons[r.IconId].Name,
				ColorId = r.ColorId,
				ColorKey = catalog.Colors.First(c => c.Id == r.ColorId).Key,
				FileUrl = files.TryGetValue((r.IconId, r.ColorId), out var key) ? mUrls.Absolute(key) : null,
				UpdatedByUserId = r.UpdatedByUserId,
				LatestUpdate = r.LatestUpdate,
			}).ToList();
		}
	}
}
