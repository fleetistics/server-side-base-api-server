using System.Text.Json;
using db_model.Companies;
using db_model.MapIcons;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.MapIcons
{
	public interface IMapIconChangeLogService
	{
		/// <summary>
		/// A page of the change log, newest first. The portal owner sees every entry; an Active user of a company sees only the entries of
		/// their own company (their company's assignment changes, never the library's or the platform's); anybody else gets <c>NotAllowed</c>.
		/// <paramref name="skip"/> must be 0 or more and <paramref name="take"/> from 1 to <see cref="MapIconChangeLogService.MaxTake"/>, else <c>Invalid</c>.
		/// </summary>
		Task<MapIconResult<MapIconChangeLogPageDto>> ListAsync(int userId, int companyId, int skip, int take, int? iconId, CancellationToken cancellationToken);
	}

	/// <summary>Serves companyMapIcons_spec.md section 6.6.</summary>
	public sealed class MapIconChangeLogService : IMapIconChangeLogService
	{
		public const int MaxTake = 200;

		private readonly IRepository mRepository;
		private readonly IMapIconPortalOwner mOwner;

		public MapIconChangeLogService(IRepository repository, IMapIconPortalOwner owner)
		{
			mRepository = repository;
			mOwner = owner;
		}

		public async Task<MapIconResult<MapIconChangeLogPageDto>> ListAsync(int userId, int companyId, int skip, int take, int? iconId, CancellationToken cancellationToken)
		{
			var owner = mOwner.IsPortalOwner(userId);
			if (!owner)
			{
				var member = await mRepository.GetQueryable<User>(u => u.Id == userId && u.CompanyId == companyId && u.StatusId == UserStatus.Active).AnyAsync(cancellationToken);
				if (!member)
				{
					return MapIconResult<MapIconChangeLogPageDto>.Fail(MapIconOutcome.NotAllowed);
				}
			}

			var errors = new Dictionary<string, string[]>();
			if (skip < 0) errors["skip"] = ["skip must be 0 or more."];
			if (take < 1 || take > MaxTake) errors["take"] = [$"take must be from 1 to {MaxTake}."];
			if (errors.Count > 0)
			{
				return MapIconResult<MapIconChangeLogPageDto>.Fields(errors);
			}

			var query = mRepository.GetQueryable<MapIconChangeLog>(l => owner || l.CompanyId == companyId);
			if (iconId != null)
			{
				query = query.Where(l => l.IconId == iconId);
			}

			var total = await query.CountAsync(cancellationToken);
			var page = await query.AsNoTracking().OrderByDescending(l => l.CreationDate).ThenByDescending(l => l.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

			var userIds = page.Where(l => l.UserId != null).Select(l => l.UserId!.Value).Distinct().ToList();
			var companyIds = page.Where(l => l.CompanyId != null).Select(l => l.CompanyId!.Value).Distinct().ToList();
			var iconIds = page.Where(l => l.IconId != null).Select(l => l.IconId!.Value).Distinct().ToList();
			var users = await mRepository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
			var companies = await mRepository.GetQueryable<Company>(c => companyIds.Contains(c.Id)).AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
			var icons = await mRepository.GetQueryable<MapIcon>(i => iconIds.Contains(i.Id)).AsNoTracking().ToDictionaryAsync(i => i.Id, i => (i.Code, i.Name), cancellationToken);
			var actions = await mRepository.GetQueryable<db_model.MapIcons.MapIconChangeAction>().AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name, cancellationToken);
			var colors = await mRepository.GetQueryable<MapIconColor>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Key, cancellationToken);

			return MapIconResult<MapIconChangeLogPageDto>.Ok(new MapIconChangeLogPageDto
			{
				Total = total,
				Items = page.Select(l => new MapIconChangeLogEntryDto
				{
					Id = l.Id,
					CreationDate = l.CreationDate,
					UserId = l.UserId,
					UserName = l.UserId != null && users.TryGetValue(l.UserId.Value, out var userName) ? userName : null,
					CompanyId = l.CompanyId,
					CompanyName = l.CompanyId != null && companies.TryGetValue(l.CompanyId.Value, out var companyName) ? companyName : null,
					ActionId = l.ActionId,
					Action = actions.TryGetValue(l.ActionId, out var action) ? action : l.ActionId.ToString(),
					IconId = l.IconId,
					IconCode = l.IconId != null && icons.TryGetValue(l.IconId.Value, out var icon) ? icon.Code : null,
					IconName = l.IconId != null && icons.TryGetValue(l.IconId.Value, out var icon2) ? icon2.Name : null,
					ColorKey = l.ColorId != null && colors.TryGetValue(l.ColorId.Value, out var color) ? color : null,
					AssignmentId = l.AssignmentId,
					Details = parseDetails(l.Details),
				}).ToList()
			});
		}

		/// <summary>The stored JSON as a value (not as an escaped string); null when there is none or it cannot be read.</summary>
		private static JsonElement? parseDetails(string? details)
		{
			if (string.IsNullOrWhiteSpace(details))
			{
				return null;
			}
			try
			{
				using var document = JsonDocument.Parse(details);
				return document.RootElement.Clone();
			}
			catch (JsonException)
			{
				return null;
			}
		}
	}
}
