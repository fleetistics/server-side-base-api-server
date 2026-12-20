using db_model.Companies;
using db_model.Gps;
using db_model.Map;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.CompanyMap
{
	/// <summary>
	/// The devices of a company's map and which of them are hidden: the rules of companyMapContext_spec.md section 6.3, in one place so that
	/// everything that must follow them (the map context, the weather at the company's vehicles) reads them the same way.
	/// </summary>
	/// <param name="ActiveDeviceIds">Active fleet devices of the company plus Active phones of its member users.</param>
	/// <param name="UserOfDevice">The user of every device that has one (the phones).</param>
	/// <param name="HiddenDeviceIds">Devices whose own privacy row, or their user's, says private: nothing about their position may reach a client.</param>
	public sealed record CompanyMapDeviceSet(List<int> ActiveDeviceIds, Dictionary<int, int> UserOfDevice, HashSet<int> HiddenDeviceIds);

	/// <summary>The outcome of <see cref="CompanyMapDeviceSetReader.CheckAccessAsync"/>.</summary>
	public enum CompanyMapAccess { Allowed, Forbidden, CompanyUnavailable }

	public static class CompanyMapDeviceSetReader
	{
		/// <summary>
		/// Who may see a company's map data: the company must be Active and an Account company (else CompanyUnavailable, 410), and the caller an Active user of it
		/// (the token's company claim alone is not enough; else Forbidden, 403). The company is checked first.
		/// </summary>
		public static async Task<CompanyMapAccess> CheckAccessAsync(IRepository repository, int currentUserId, int companyId, CancellationToken cancellationToken)
		{
			var companyOk = await repository.GetQueryable<Company>(c => c.Id == companyId && c.StatusId == CompanyStatus.Active && c.KindId == CompanyKind.Account)
				.AnyAsync(cancellationToken);
			if (!companyOk) return CompanyMapAccess.CompanyUnavailable;
			var callerOk = await repository.GetQueryable<User>(u => u.Id == currentUserId && u.CompanyId == companyId && u.StatusId == UserStatus.Active)
				.AnyAsync(cancellationToken);
			return callerOk ? CompanyMapAccess.Allowed : CompanyMapAccess.Forbidden;
		}

		/// <summary>The ids of the company's Active users, sorted: the members whose phones appear on the company map.</summary>
		public static Task<List<int>> ReadMemberIdsAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<User>(u => u.CompanyId == companyId && u.StatusId == UserStatus.Active)
				.AsNoTracking()
				.Select(u => u.Id)
				.OrderBy(id => id)
				.ToListAsync(cancellationToken);

		/// <summary>
		/// The current device set (Active only; map states are selected by device id, never by their own company id) and the privacy outcome.
		/// Fleet devices belong to the company; phones belong to their (member) user. A device is hidden when its own row or its user's row says private.
		/// </summary>
		public static async Task<CompanyMapDeviceSet> ReadAsync(IRepository repository, int companyId, IReadOnlyCollection<int> memberIds, CancellationToken cancellationToken)
		{
			var activeDevices = await repository.GetQueryable<GpsDevice>(d => d.StatusId == GpsDeviceStatus.Active && (
					(d.CompanyId == companyId && d.ProviderId != GpsDeviceProvider.Mobile)
					|| (d.ProviderId == GpsDeviceProvider.Mobile && d.UserId != null && memberIds.Contains(d.UserId.Value))))
				.AsNoTracking()
				.Select(d => new { d.Id, d.UserId })
				.ToListAsync(cancellationToken);
			var activeDeviceIds = activeDevices.Select(d => d.Id).ToList();
			var userOfDevice = activeDevices.Where(d => d.UserId != null).ToDictionary(d => d.Id, d => d.UserId!.Value);

			// Privacy: a device is hidden when its own row or its user's row says private.
			var privateDeviceIds = await repository.GetQueryable<GpsDeviceLocationPrivacy>(p => p.PrivacyMode == 1 && activeDeviceIds.Contains(p.GpsDeviceId))
				.AsNoTracking().Select(p => p.GpsDeviceId).ToListAsync(cancellationToken);
			var privateUserIds = await repository.GetQueryable<UserLocationPrivacy>(p => p.PrivacyMode == 1 && memberIds.Contains(p.UserId))
				.AsNoTracking().Select(p => p.UserId).ToHashSetAsync(cancellationToken);
			var hiddenIds = privateDeviceIds.ToHashSet();
			foreach (var (deviceId, userId) in userOfDevice)
			{
				if (privateUserIds.Contains(userId)) hiddenIds.Add(deviceId);
			}
			return new CompanyMapDeviceSet(activeDeviceIds, userOfDevice, hiddenIds);
		}
	}
}
