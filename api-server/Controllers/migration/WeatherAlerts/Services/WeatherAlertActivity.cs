using System.Linq.Expressions;
using db_model.WeatherAlerts;

namespace api_server.WeatherAlerts
{
	/// <summary>
	/// The one rule for "this alert is active" everywhere the API reads alerts (map context, shapes, details): the feeder has not ended it AND its end time is still ahead,
	/// <c>EndedDate IS NULL AND coalesce(EndDate, ExpirationDate) > now</c>. It is the feeder's own sweep rule (<c>EndExpiredAsync</c>), applied here too because the sweep runs
	/// about once a minute and OpenWeather alerts often arrive already past their end. An alert with both dates null is inactive: the sweep never ends those, so they would stay forever.
	/// Upcoming alerts (start in the future) are active; the portal decides from <c>StartDate</c> how to show them.
	/// </summary>
	public static class WeatherAlertActivity
	{
		public static Expression<Func<WeatherAlert, bool>> Active(DateTime now, bool includeMarine = true) =>
			a => a.EndedDate == null && (a.EndDate ?? a.ExpirationDate) > now && (includeMarine || !a.IsMarine);

		public static bool IsActive(WeatherAlert alert, DateTime now) =>
			alert.EndedDate == null && (alert.EndDate ?? alert.ExpirationDate) is { } end && end > now;
	}
}
