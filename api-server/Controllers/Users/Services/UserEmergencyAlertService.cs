using db_model.UserManagement;
using exs.Commons;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace api_server.Users
{
	public interface IUserEmergencyAlertService
	{
		Task<UserEmergencyAlertDto> CreateMyEmergencyAlertAsync(int userId, int? companyId, int? mobileGpsDeviceId, CreateUserEmergencyAlertDto body, CancellationToken cancellationToken);

		/// <summary>Null when the user has no active (uncompleted) emergency alert.</summary>
		Task<MyUserEmergencyAlertDto?> GetMyActiveEmergencyAlertAsync(int userId, CancellationToken cancellationToken);

		/// <summary>Completes the user's active (uncompleted) emergency alert. Null when there is none.</summary>
		Task<UserEmergencyAlertDto?> CompleteMyEmergencyAlertAsync(int userId, CompleteUserEmergencyAlertDto body, CancellationToken cancellationToken);

		/// <summary>Creates an alert on behalf of another user of the same company. Null when that user is not in the caller's company.</summary>
		Task<UserEmergencyAlertDto?> CreateUserEmergencyAlertAsync(int targetUserId, int? companyId, CreateUserEmergencyAlertDto body, CancellationToken cancellationToken);

		/// <summary>Completes the active alert of another user of the same company (e.g. a team member cancelling a colleague's SOS). Null when there is none.</summary>
		Task<UserEmergencyAlertDto?> CompleteUserEmergencyAlertAsync(int targetUserId, int? companyId, CompleteUserEmergencyAlertDto body, CancellationToken cancellationToken);
	}

	public sealed class UserEmergencyAlertService : IUserEmergencyAlertService
	{
		public UserEmergencyAlertService(IRepository repository)
		{
			mRepository = repository;
		}

		public async Task<UserEmergencyAlertDto> CreateMyEmergencyAlertAsync(int userId, int? companyId, int? mobileGpsDeviceId, CreateUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
            var entity = await activeAlertQuery(userId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			if (entity != null) throw new TUserMessageException("An active alert already exists.");
            entity = new UserEmergencyAlert
			{
				UserId = userId,
				GpsDeviceId = mobileGpsDeviceId,
				CompanyId = companyId,
				CreatedDate = DateTime.UtcNow,
                // NTS convention: X = longitude, Y = latitude; SRID 4326 (WGS84) for geography columns.
                Location = body.Latitude.HasValue && body.Longitude.HasValue ? sGeometryFactory.CreatePoint(new Coordinate(body.Longitude.Value, body.Latitude.Value)) : null,
                //Latitude = (float?)body.Latitude,
                //Longitude = (float?)body.Longitude,
                StatusId = UserEmergencyAlertStatus.Active
			};
			mRepository.Create(entity);
			await mRepository.SaveAsync(cancellationToken);

			return new UserEmergencyAlertDto(entity);
		}

		public async Task<MyUserEmergencyAlertDto?> GetMyActiveEmergencyAlertAsync(int userId, CancellationToken cancellationToken)
		{
			var entity = await activeAlertQuery(userId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
			return entity == null ? null : new MyUserEmergencyAlertDto(entity);
		}

		public async Task<UserEmergencyAlertDto?> CompleteMyEmergencyAlertAsync(int userId, CompleteUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			var entity = await activeAlertQuery(userId).FirstOrDefaultAsync(cancellationToken);
			if (entity == null) return null;

			entity.CompletedDate = DateTime.UtcNow;
			//entity.CompleteLatitude = (float?)body.CompleteLatitude;
			//entity.CompleteLongitude = (float?)body.CompleteLongitude;
			entity.StatusId = UserEmergencyAlertStatus.ColosedByUser;

			await mRepository.SaveAsync(cancellationToken);
			return new UserEmergencyAlertDto(entity);
		}

		public async Task<UserEmergencyAlertDto?> CreateUserEmergencyAlertAsync(int targetUserId, int? companyId, CreateUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			if (companyId == null) return null;
			var inCompany = await mRepository.GetQueryable<db_model.UserManagement.User>(u => u.Id == targetUserId && u.CompanyId == companyId).AsNoTracking().AnyAsync(cancellationToken);
			if (!inCompany) return null;
			return await CreateMyEmergencyAlertAsync(targetUserId, companyId, null, body, cancellationToken);
		}

		public async Task<UserEmergencyAlertDto?> CompleteUserEmergencyAlertAsync(int targetUserId, int? companyId, CompleteUserEmergencyAlertDto body, CancellationToken cancellationToken)
		{
			// Only alerts of the caller's own company can be closed by someone else.
			var entity = await activeAlertQuery(targetUserId).Where(e => e.CompanyId == companyId).FirstOrDefaultAsync(cancellationToken);
			if (entity == null) return null;

			entity.CompletedDate = DateTime.UtcNow;
			entity.StatusId = UserEmergencyAlertStatus.ColosedByUser;

			await mRepository.SaveAsync(cancellationToken);
			return new UserEmergencyAlertDto(entity);
		}

		// The active alert is the most recent one this user hasn't closed yet - there's no
		// separate "current alert" pointer, so it's derived by query every time.
		private IQueryable<UserEmergencyAlert> activeAlertQuery(int userId) =>
			mRepository.GetQueryable<UserEmergencyAlert>(e => e.UserId == userId && e.StatusId == UserEmergencyAlertStatus.Active);

		private readonly IRepository mRepository;
		private static readonly GeometryFactory sGeometryFactory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
	}
}
