using System.Globalization;
using api_server.Jobs;
using api_server.Services.Notifications;
using db_model.CitizenManager;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace api_server.CitizenManager
{
	/// <summary>What the staff form and the public form share: the checks of a new case, its number and the lock of the numbering.</summary>
	internal static class CitizenCaseCreation
	{
		/// <summary>First key of pg_advisory_xact_lock(key1, key2): the numbering of citizen cases. The second key is the company id.</summary>
		private const int LockClass = 0x43544943; // "CTIC"

		public static string NumberOf(int year, int number) => string.Create(CultureInfo.InvariantCulture, $"CM-{year}-{number:D4}");

		/// <summary>
		/// The case of a request, without company, number, source and date; null when something is wrong, with the messages in <paramref name="errors"/>.
		/// </summary>
		public static CitizenCase? Check(CitizenCaseCreateDto request, bool nameRequired, Dictionary<string, string[]> errors)
		{
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			string? Text(string field, string? value, int length)
			{
				var text = JobText.Clean(value);
				if (text?.Length > length) Bad(field, $"At most {length:N0} characters.");
				return text;
			}

			var category = CitizenLists.Category(request.CategoryCode);
			if (category == null) Bad("CategoryCode", "Choose a category.");
			else if (category.Subs.All(s => s.Code != request.SubCode)) Bad("SubCode", "Choose what describes it best.");
			var description = Text("Description", request.Description, CitizenLimits.Description);
			if (description == null) Bad("Description", "Describe the problem.");
			var location = Text("Location", request.Location, CitizenLimits.Location);
			if (location == null) Bad("Location", "Enter the location.");
			var priority = request.PriorityId ?? CitizenPriority.Medium;
			if (priority is < CitizenPriority.Low or > CitizenPriority.Urgent) Bad("PriorityId", "Choose a priority.");
			Point? point = null;
			if (request.Latitude != null || request.Longitude != null)
			{
				if (request.Latitude is double lat && request.Longitude is double lon && lat is >= -90 and <= 90 && lon is >= -180 and <= 180)
					point = new Point(lon, lat) { SRID = 4326 };
				else Bad("Location", "The point is not valid.");
			}

			var name = Text("ReporterName", request.ReporterName, CitizenLimits.Name);
			var email = Text("ReporterEmail", request.ReporterEmail, CitizenLimits.Email);
			var phone = Text("ReporterPhone", request.ReporterPhone, CitizenLimits.Phone);
			if (request.IsAnonymous)
			{
				// Refused, not silently dropped.
				const string refused = "An anonymous case has no contact data.";
				if (name != null) Bad("ReporterName", refused);
				if (email != null) Bad("ReporterEmail", refused);
				if (phone != null) Bad("ReporterPhone", refused);
			}
			else
			{
				if (name == null && nameRequired) Bad("ReporterName", "Enter the name, or make the case anonymous.");
				if (email != null && !UserEmailDestinationResolver.IsBareAddress(email)) Bad("ReporterEmail", "Enter a valid email address.");
			}
			return errors.Count > 0 ? null : new CitizenCase
			{
				CategoryCode = category!.Code, SubCode = request.SubCode!, Description = description!, Location = location!, Point = point,
				IsAnonymous = request.IsAnonymous, ReporterName = name, ReporterEmail = email, ReporterPhone = phone, PriorityId = priority, StatusId = CitizenStatus.New,
			};
		}

		/// <summary>Held until the transaction ends: the company's cases get their numbers one after the other.</summary>
		public static Task LockNumberingAsync(IRepository repository, int companyId, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);

		/// <summary>Numbers and saves a checked case, inside a transaction that holds the numbering lock.</summary>
		public static async Task InsertAsync(IRepository repository, CitizenCase row, int companyId, DateTime now, TimeZoneInfo zone, CancellationToken cancellationToken)
		{
			var year = (short)TimeZoneInfo.ConvertTimeFromUtc(now, zone).Year;
			var last = await repository.GetQueryable<CitizenCase>(c => c.CompanyId == companyId && c.Year == year).AsNoTracking().MaxAsync(c => (int?)c.Number, cancellationToken) ?? 0;
			row.CompanyId = companyId;
			row.Year = year;
			row.Number = last + 1;
			row.CreationDate = now;
			repository.Create(row);
			await repository.SaveAsync(cancellationToken);
		}
	}
}
