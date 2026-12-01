using db_model.Missions;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Missions
{
	public interface IUserFavoriteService
	{
		/// <summary>Ids of the users the given user marked as favorite in the given company.</summary>
		Task<List<int>> GetMyFavoriteUserIdsAsync(int userId, int companyId, CancellationToken cancellationToken);

		/// <summary>Adds (<paramref name="isFavorite"/> true) or removes (false) <paramref name="favoriteUserId"/> from the user's favorites in the company. Idempotent.</summary>
		Task SetFavoriteUserAsync(int userId, int companyId, int favoriteUserId, bool isFavorite, CancellationToken cancellationToken);
	}

	public sealed class UserFavoriteService : IUserFavoriteService
	{
		public UserFavoriteService(IRepository repository, ILogger<UserFavoriteService> logger)
		{
			mRepository = repository;
			mLogger = logger;
		}

		public async Task<List<int>> GetMyFavoriteUserIdsAsync(int userId, int companyId, CancellationToken cancellationToken)
		{
			return await mRepository.GetQueryable<MissionUserFavorite>(e => e.UserId == userId && e.CompanyId == companyId)
				.Select(e => e.FavoriteUserId)
				.ToListAsync(cancellationToken);
		}

		public async Task SetFavoriteUserAsync(int userId, int companyId, int favoriteUserId, bool isFavorite, CancellationToken cancellationToken)
		{
			var entity = await mRepository.GetQueryable<MissionUserFavorite>(e => e.UserId == userId && e.CompanyId == companyId && e.FavoriteUserId == favoriteUserId)
				.FirstOrDefaultAsync(cancellationToken);

			if (isFavorite)
			{
				if (entity != null) return;
				mRepository.Create(new MissionUserFavorite
				{
					UserId = userId,
					CompanyId = companyId,
					FavoriteUserId = favoriteUserId,
					LatestUpdate = DateTime.UtcNow
				});
				try
				{
					await mRepository.SaveAsync(cancellationToken);
				}
				catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
				{
					// A concurrent request added the same favorite: the end state is what was asked for.
					mLogger.LogInformation("SetFavoriteUser user {UserId} company {CompanyId}: favorite {FavoriteUserId} already added concurrently", userId, companyId, favoriteUserId);
				}
			}
			else
			{
				if (entity == null) return;
				mRepository.Delete(entity);
				await mRepository.SaveAsync(cancellationToken);
			}
		}

		private readonly IRepository mRepository;
		private readonly ILogger mLogger;
	}
}
