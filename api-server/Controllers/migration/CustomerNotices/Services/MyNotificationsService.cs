using db_model.CustomerNotices;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CustomerNotices
{
	/// <summary>The notifications of one person in one company. Every query is filtered by both.</summary>
	public interface IMyNotificationsService
	{
		Task<MyNotificationStatusDto> StatusAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<MyNotificationPageDto> ListAsync(int companyId, int userId, int? before, CancellationToken cancellationToken);
		/// <summary>False when this person has no such notification.</summary>
		Task<bool> SetReadAsync(int companyId, int userId, int id, bool read, CancellationToken cancellationToken);
		Task ReadAllAsync(int companyId, int userId, int upToId, CancellationToken cancellationToken);
		Task<bool> DismissAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	public sealed class MyNotificationsService : IMyNotificationsService
	{
		private const int PageSize = 20;
		private const int MaxWindows = 20;

		public MyNotificationsService(IRepository repository, TimeProvider time)
		{
			mRepository = repository;
			mTime = time;
		}

		private IQueryable<UserNotification> Mine(int companyId, int userId) =>
			mRepository.GetQueryable<UserNotification>(n => n.CompanyId == companyId && n.UserId == userId);

		private IQueryable<UserNotification> Active(int companyId, int userId)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			return Mine(companyId, userId).Where(n => n.EndDate == null || n.EndDate > now).AsNoTracking();
		}

		public async Task<MyNotificationStatusDto> StatusAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var active = Active(companyId, userId);
			var windows = await active.Where(n => n.InWindow && n.DismissedDate == null).OrderBy(n => n.Id).Take(MaxWindows).ToListAsync(cancellationToken);
			return new MyNotificationStatusDto
			{
				Unread = await active.CountAsync(n => n.InBell && n.ReadDate == null, cancellationToken),
				Windows = windows.Select(ToDto).ToList(),
			};
		}

		public async Task<MyNotificationPageDto> ListAsync(int companyId, int userId, int? before, CancellationToken cancellationToken)
		{
			var items = Active(companyId, userId).Where(n => n.InBell);
			if (before is { } id) items = items.Where(n => n.Id < id);
			var found = await items.OrderByDescending(n => n.Id).Take(PageSize + 1).ToListAsync(cancellationToken);
			return new MyNotificationPageDto { Items = found.Take(PageSize).Select(ToDto).ToList(), HasMore = found.Count > PageSize };
		}

		public async Task<bool> SetReadAsync(int companyId, int userId, int id, bool read, CancellationToken cancellationToken)
		{
			var item = Mine(companyId, userId).Where(n => n.Id == id);
			if (!await item.AnyAsync(cancellationToken)) return false;
			DateTime? readDate = read ? mTime.GetUtcNow().UtcDateTime : null;
			// Only a change of state is written: the first reading date stays. A direct update, so marking all read cannot make it fail.
			await item.Where(n => (n.ReadDate != null) != read)
				.ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadDate, readDate), cancellationToken);
			return true;
		}

		public async Task ReadAllAsync(int companyId, int userId, int upToId, CancellationToken cancellationToken)
		{
			var now = mTime.GetUtcNow().UtcDateTime;
			await Mine(companyId, userId).Where(n => n.InBell && n.ReadDate == null && n.Id <= upToId)
				.ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadDate, now), cancellationToken);
		}

		public async Task<bool> DismissAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			if (!await Mine(companyId, userId).AnyAsync(n => n.Id == id && n.InWindow, cancellationToken)) return false;
			var now = mTime.GetUtcNow().UtcDateTime;
			// The first dismissal and the first reading stay.
			await Mine(companyId, userId).Where(n => n.Id == id)
				.ExecuteUpdateAsync(set => set.SetProperty(n => n.DismissedDate, n => n.DismissedDate ?? now).SetProperty(n => n.ReadDate, n => n.ReadDate ?? now), cancellationToken);
			return true;
		}

		private static MyNotificationDto ToDto(UserNotification n) => new()
		{
			Id = n.Id, SeverityId = n.SeverityId, Title = n.Title, Body = n.Body, CreationDate = n.CreationDate, IsRead = n.ReadDate != null,
		};

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
	}
}
