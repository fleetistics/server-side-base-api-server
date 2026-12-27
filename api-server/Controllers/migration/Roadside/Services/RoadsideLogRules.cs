using api_server.AuditLogs;
using api_server.Training;
using db_model.Assets;
using db_model.Roadside;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Roadside
{
	/// <summary>Which events count, for the board's figures and for the log alike.</summary>
	internal static class RoadsideDays
	{
		/// <summary>Events that started on the company days <paramref name="from"/> to <paramref name="to"/>, both included; a missing day does not limit.</summary>
		public static IQueryable<RoadsideEvent> Started(this IQueryable<RoadsideEvent> events, DateOnly? from, DateOnly? to, TimeZoneInfo zone)
		{
			if (from is { } first)
			{
				var since = AuditLogRules.StartOfDayUtc(first, zone);
				events = events.Where(e => e.CreationDate >= since);
			}
			if (to is { } last && last < DateOnly.MaxValue)
			{
				var until = AuditLogRules.StartOfDayUtc(last.AddDays(1), zone);
				events = events.Where(e => e.CreationDate < until);
			}
			return events;
		}

		/// <summary>A cancelled event counts nowhere and is listed only when asked for.</summary>
		public static IQueryable<RoadsideEvent> Counted(this IQueryable<RoadsideEvent> events) => events.Where(e => e.StatusId != RoadsideStatus.Cancelled);
	}

	internal sealed record RoadsideAsset(string Code, string? Name);

	/// <summary>The asset and the member names that a set of events refers to.</summary>
	internal sealed class RoadsideNames(Dictionary<int, RoadsideAsset> assets, Dictionary<int, string> users)
	{
		public RoadsideAsset? Asset(int id) => assets.GetValueOrDefault(id);
		public string? User(int? id) => id is int known ? users.GetValueOrDefault(known) : null;

		public static async Task<RoadsideNames> LoadAsync(IRepository repository, int companyId, IReadOnlyCollection<RoadsideEvent> events, CancellationToken cancellationToken)
		{
			var assetIds = events.Select(e => e.CompanyAssetId).Distinct().ToList();
			var assets = await repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && assetIds.Contains(a.Id)).AsNoTracking()
				.Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model }).ToListAsync(cancellationToken);
			var userIds = events.SelectMany(e => new[] { e.DriverUserId, e.CreatedByUserId, e.AcknowledgedByUserId, e.DispatchedByUserId, e.ResolvedByUserId, e.CancelledByUserId })
				.OfType<int>().Distinct().ToList();
			var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName }).ToListAsync(cancellationToken);
			return new RoadsideNames(
				assets.ToDictionary(a => a.Id, a =>
				{
					var about = string.Join(' ', new[] { a.Year?.ToString(), a.Make, a.Model }.Where(x => !string.IsNullOrWhiteSpace(x)));
					return new RoadsideAsset(a.AssetCode, about.Length > 0 ? about : null);
				}),
				users.ToDictionary(u => u.Id, u => TrainingMembers.NameOf(u.DisplayName, u.FirstName, u.LastName)));
		}
	}
}
