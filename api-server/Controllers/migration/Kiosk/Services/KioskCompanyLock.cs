using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Kiosk
{
	/// <summary>One write of a company's time clock at a time, so two devices cannot both judge the same last action.</summary>
	internal static class KioskCompanyLock
	{
		private const int LockClass = 0x4B494F53; // "KIOS"

		public static Task WaitAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);
	}
}
