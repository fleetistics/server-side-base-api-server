using api_server.DemoAccounts;
using System.Globalization;
using System.Net;
using api_server.AuditLogs;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.OutboxResults;
using api_server.ScheduledReports;
using api_server.Services.Notifications;
using db_model.Assets;
using db_model.Companies;
using db_model.Rideshare;
using db_model.ScheduledReports;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using exs.notifications_contracts;
using exs.notifications_model.Outbox;
using exs.notifications_service.Interfaces;
using exs.notifications_service.Sender;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	/// <summary>
	/// Sends the due reminder emails of reservations to their drivers and copies their results from the outbox, as the roadside notices do. An email is
	/// sent again only when it is certain that nothing was sent; one that could not be sent within an hour after it was due is given up. Names,
	/// addresses and texts are never logged.
	/// </summary>
	public sealed class RideshareDelivery(IRepository repository, IServiceProvider services, ICompanySettingsService companySettings, TimeProvider time)
	{
		private const int Batch = 100;
		/// <summary>An email expires some time after it enters the outbox, so only so many of ours wait there.</summary>
		private const int MaxPending = 200;
		private const string RefPrefix = "rv-";
		private static readonly TimeSpan SendLimit = TimeSpan.FromMinutes(60);
		/// <summary>An accepted email whose result never arrives is left as it is after a week.</summary>
		private static readonly TimeSpan ResultLimit = TimeSpan.FromDays(7);
		private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

		public async Task RunAsync(CancellationToken cancellationToken)
		{
			await CopyResultsAsync(cancellationToken);
			await GiveUpAsync(cancellationToken);
			// Without the writer email is off: the emails wait, until they are too old.
			if (services.GetService<EmailOutboxWriter>() != null) await SendAsync(services.GetRequiredService<INotificationSender>(), cancellationToken);
		}

		private async Task GiveUpAsync(CancellationToken cancellationToken)
		{
			var before = time.GetUtcNow().UtcDateTime - SendLimit;
			await repository.GetQueryable<RideshareNotice>(n => n.EmailStatusId == ReportEmailStatus.Waiting && n.DueDate < before)
				.ExecuteUpdateAsync(set => set.SetProperty(n => n.EmailStatusId, ReportEmailStatus.Failed).SetProperty(n => n.Problem, "The email could not be sent in time."),
					cancellationToken);
		}

		private async Task SendAsync(INotificationSender sender, CancellationToken cancellationToken)
		{
			var pending = await repository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && o.State == OutboxState.Pending && o.Ref!.StartsWith(RefPrefix))
				.AsNoTracking().CountAsync(cancellationToken);
			var take = Math.Min(Batch, MaxPending - pending);
			if (take <= 0) return;

			var db = repository.DbContext;
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				// The reservations first, as in the changes, then their notices; what somebody else holds is left for the next pass.
				var reservationIds = await db.Database.SqlQuery<int>($"""
					SELECT r."Id" AS "Value" FROM rideshare_reservation r
					WHERE r."Id" IN (SELECT n."ReservationId" FROM rideshare_notice n WHERE n."EmailStatusId" = {ReportEmailStatus.Waiting} AND n."DueDate" <= {now}
						AND (n."NextAttempt" IS NULL OR n."NextAttempt" <= {now}) ORDER BY n."DueDate", n."Id" LIMIT {take})
					FOR UPDATE SKIP LOCKED
					""").ToArrayAsync(cancellationToken);
				if (reservationIds.Length == 0) return;
				var ids = await db.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM rideshare_notice
					WHERE "ReservationId" = ANY({reservationIds}) AND "EmailStatusId" = {ReportEmailStatus.Waiting} AND "DueDate" <= {now}
						AND ("NextAttempt" IS NULL OR "NextAttempt" <= {now})
					ORDER BY "DueDate", "Id" LIMIT {take} FOR UPDATE SKIP LOCKED
					""").ToListAsync(cancellationToken);
				if (ids.Count == 0) return;

				var emails = await repository.GetQueryable<RideshareNotice>(n => ids.Contains(n.Id)).AsTracking().ToListAsync(cancellationToken);
				var reservations = await repository.GetQueryable<RideshareReservation>(r => reservationIds.Contains(r.Id)).AsNoTracking()
					.ToDictionaryAsync(r => r.Id, cancellationToken);
				var assetIds = reservations.Values.Select(r => r.CompanyAssetId).Distinct().ToList();
				var assets = await repository.GetQueryable<CompanyAsset>(a => assetIds.Contains(a.Id)).AsNoTracking()
					.Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model }).ToDictionaryAsync(a => a.Id, cancellationToken);
				var parking = await repository.GetQueryable<RideshareAsset>(a => assetIds.Contains(a.CompanyAssetId)).AsNoTracking()
					.ToDictionaryAsync(a => a.CompanyAssetId, a => a.ParkingSpace, cancellationToken);
				var keyBoxes = await RideshareCommon.KeyBoxSerialsAsync(repository, assetIds, cancellationToken);
				var userIds = emails.Select(e => e.DriverUserId).Distinct().ToList();
				var companyIds = emails.Select(e => e.CompanyId).Distinct().ToList();
				var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
					.Select(u => new { u.Id, u.Email, u.DisplayName, u.StatusId }).ToDictionaryAsync(u => u.Id, cancellationToken);
				var members = (await repository.GetQueryable<User2Company>(m => companyIds.Contains(m.CompanyId) && userIds.Contains(m.UserId)
						&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
					.Select(m => new { m.CompanyId, m.UserId }).ToListAsync(cancellationToken)).Select(m => (m.CompanyId, m.UserId)).ToHashSet();
				var settings = await repository.GetQueryable<RideshareSettings>(s => companyIds.Contains(s.CompanyId)).AsNoTracking()
					.ToDictionaryAsync(s => s.CompanyId, cancellationToken);
				var zones = new Dictionary<int, TimeZoneInfo>();
				foreach (var companyId in companyIds) zones[companyId] = AuditLogRules.ZoneOf(await companySettings.GetTimeZoneIdAsync(companyId, cancellationToken));

				var demos = await DemoCompanies.AmongAsync(repository, companyIds, cancellationToken);
				foreach (var email in emails)
				{
					var reservation = reservations[email.ReservationId];
					var user = users[email.DriverUserId];
					var address = user.Email?.Trim();
					email.NextAttempt = null;
					if (demos.Contains(email.CompanyId))
					{
						email.EmailStatusId = ReportEmailStatus.Canceled;
						email.Problem = DemoCompanies.NothingSent;
						continue;
					}
					var wanted = email.ReminderId switch
					{
						RideshareReminder.Made => reservation.StatusId != RideshareStatus.Canceled,
						RideshareReminder.Pickup or RideshareReminder.KeyPickup => reservation.StatusId == RideshareStatus.Reserved,
						_ => reservation.StatusId == RideshareStatus.CheckedOut,
					};
					if (!wanted || reservation.DriverUserId != email.DriverUserId)
					{
						email.EmailStatusId = ReportEmailStatus.Canceled;
						email.Problem = "The reservation no longer calls for it.";
						continue;
					}
					if (user.StatusId != UserStatus.Active || !members.Contains((email.CompanyId, email.DriverUserId)))
					{
						email.EmailStatusId = ReportEmailStatus.Canceled;
						email.Problem = "No longer a member of the company.";
						continue;
					}
					if (!UserEmailDestinationResolver.IsBareAddress(address))
					{
						Fail(email, "No email address");
						continue;
					}
					var company = settings.GetValueOrDefault(email.CompanyId);
					if (company?.PortalUrl is not { } portal)
					{
						Fail(email, "The portal's address is not known.");
						continue;
					}
					var asset = assets[reservation.CompanyAssetId];
					var (subject, text, html) = Email(email.ReminderId, reservation,
						string.Join(" · ", new[] { asset.AssetCode, RideshareCommon.AssetName(asset.Year, asset.Make, asset.Model) }.Where(p => p.Length > 0)),
						parking.GetValueOrDefault(reservation.CompanyAssetId), company, zones[email.CompanyId], portal, keyBoxes.GetValueOrDefault(reservation.CompanyAssetId));
					var emailRef = RefPrefix + Guid.NewGuid().ToString("N");
					try
					{
						sender.CreateEmail(repository, new EmailMessage
						{
							To = address!, ToName = IncidentRules.Line(user.DisplayName), Subject = subject, Text = text, Html = html, Ref = emailRef,
						});
						email.EmailStatusId = ReportEmailStatus.Sending;
						email.EmailRef = emailRef;
						email.EmailDate = now;
						email.Attempts++;
						email.Problem = null;
					}
					// One bad address fails that email only. Refused before anything was added.
					catch (ArgumentException)
					{
						Fail(email, "The address cannot be used.");
					}
				}
				// One save: the emails and the states.
				await repository.SaveAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
			});
		}

		private static void Fail(RideshareNotice email, string reason)
		{
			email.EmailStatusId = ReportEmailStatus.Failed;
			email.Problem = reason;
		}

		/// <summary>Number, asset, times, parking space, the key text that fits, and a link.</summary>
		internal static (string Subject, string Text, string Html) Email(short reminder, RideshareReservation r, string asset, string? parking, RideshareSettings settings,
			TimeZoneInfo zone, string portal, string? keyBox = null)
		{
			var number = RideshareCommon.Number(r.Number);
			var (subject, lead) = reminder switch
			{
				RideshareReminder.Made => ($"Reservation {number} confirmed", "Your reservation is confirmed."),
				RideshareReminder.Pickup => ($"Your reservation {number} starts soon", "Your reservation starts soon."),
				RideshareReminder.KeyPickup => ($"Keys for reservation {number}", "Where to get the keys and where the asset is parked."),
				RideshareReminder.DropOff => ($"Your reservation {number} ends soon", "Your reservation ends soon — plan to return the asset on time."),
				RideshareReminder.KeyDropOff => ($"Returning the keys of reservation {number}", "Where to park and how to return the keys."),
				_ => ($"Fuel before you return: {number}", "Return the asset with at least a ¾ tank."),
			};
			string At(DateTime utc) => RideshareCommon.Local(utc, zone).ToString("MMM d, yyyy, h:mm tt", English);
			var link = $"{portal}/rideshare?open={r.Id.ToString(CultureInfo.InvariantCulture)}";
			var facts = new List<(string Name, string Value)>
			{
				("Number", number), ("Asset", IncidentRules.Line(asset) ?? ""), ("Pickup", $"{At(r.StartDate)} ({zone.Id})"), ("Return", $"{At(r.EndDate)} ({zone.Id})"),
			};
			if (IncidentRules.Line(parking) is { } place) facts.Add(("Parking space", place));
			if (reminder is RideshareReminder.Made or RideshareReminder.KeyPickup && !string.IsNullOrWhiteSpace(settings.KeyPickupText))
				facts.Add(("Key pickup", settings.KeyPickupText));
			// The serial only; a box code is never in an email.
			if (reminder == RideshareReminder.KeyPickup && IncidentRules.Line(keyBox) is { } box) facts.Add(("Key box", box));
			if (reminder is RideshareReminder.Made or RideshareReminder.KeyDropOff && !string.IsNullOrWhiteSpace(settings.KeyDropoffText))
				facts.Add(("Key drop off", settings.KeyDropoffText));

			var text = $"{lead}\n\n" + string.Concat(facts.Select(f => $"{f.Name}: {f.Value}\n")) + $"\nSign in to open the reservation: {link}\n";
			var html = $"<div style=\"font-family:Arial,sans-serif;font-size:14px;line-height:1.6\"><p>{WebUtility.HtmlEncode(lead)}</p><p>"
				+ string.Join("<br>", facts.Select(f => $"<strong>{WebUtility.HtmlEncode(f.Name)}:</strong> {WebUtility.HtmlEncode(f.Value).Replace("\r", "").Replace("\n", "<br>")}"))
				+ $"</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Sign in to open the reservation</a></p></div>";
			return (IncidentRules.Line($"{subject}: {asset}")!, text, html);
		}

		private async Task CopyResultsAsync(CancellationToken cancellationToken)
		{
			var oldest = time.GetUtcNow().UtcDateTime - ResultLimit;
			var unfinished = await repository.GetQueryable<RideshareNotice>(e => e.EmailStatusId == ReportEmailStatus.Sending
					|| (e.EmailStatusId == ReportEmailStatus.Accepted && e.EmailDate > oldest))
				.AsNoTracking().OrderBy(e => e.Id).Select(e => new { e.Id, e.EmailStatusId, e.EmailRef, e.Attempts }).ToListAsync(cancellationToken);

			foreach (var part in unfinished.Chunk(500))
			{
				var refs = part.Select(e => e.EmailRef).ToList();
				var mails = await repository.GetQueryable<OutboxMessage>(o => o.Channel == Channels.Email && refs.Contains(o.Ref)).AsNoTracking()
					.Select(o => new { o.Ref, o.State, o.ResultStatus, o.ErrorKind }).ToListAsync(cancellationToken);
				var byRef = mails.ToDictionary(m => m.Ref!);
				foreach (var e in part)
				{
					short status;
					string? problem = null;
					var notSent = false;
					if (!byRef.TryGetValue(e.EmailRef!, out var mail))
					{
						// Finished rows are pruned after a while. Unknown is never sent again.
						if (e.EmailStatusId == ReportEmailStatus.Accepted) continue;
						(status, problem) = (ReportEmailStatus.Failed, "The result is not known.");
					}
					else
					{
						(status, problem, notSent) = OutboxResultMapping.Of(mail.State, mail.ResultStatus, mail.ErrorKind);
					}
					if (status == e.EmailStatusId) continue;
					DateTime? next = null;
					if (notSent && e.Attempts <= ScheduledReportLimits.Retries)
					{
						status = ReportEmailStatus.Waiting;
						next = time.GetUtcNow().UtcDateTime + ReportDelivery.RetryAfter(e.Attempts);
					}
					// Only from the email that was read, so two servers cannot set it back.
					await repository.GetQueryable<RideshareNotice>(x => x.Id == e.Id && x.EmailStatusId == e.EmailStatusId && x.EmailRef == e.EmailRef)
						.ExecuteUpdateAsync(set => set.SetProperty(x => x.EmailStatusId, status).SetProperty(x => x.Problem, problem).SetProperty(x => x.NextAttempt, next),
							cancellationToken);
				}
			}
		}
	}
}
