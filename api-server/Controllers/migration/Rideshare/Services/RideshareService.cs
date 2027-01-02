using System.Globalization;
using api_server.CompanySettings;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Jobs;
using api_server.Training;
using db_model.Assets;
using db_model.Rideshare;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Rideshare
{
	/// <summary><see cref="Code"/> is empty when it was done.</summary>
	public sealed record RideshareResult(RideshareReservationDto? Reservation = null, int Status = StatusCodes.Status200OK, string? Code = null, string? Detail = null,
		Dictionary<string, string[]>? Errors = null);

	public sealed record RideshareAssetResult(RideshareAssetDto? Asset = null, int Status = StatusCodes.Status200OK, string? Code = null, string? Detail = null,
		Dictionary<string, string[]>? Errors = null, List<RideshareReservationRowDto>? Coming = null, string? TimeZoneId = null);

	/// <summary>
	/// The changes of reservations and assets. Locks in this order: the rideshare rows of the assets (by asset id), the reservation, the company's
	/// advisory lock. The database itself refuses two reserved or checked out reservations of an asset that overlap.
	/// </summary>
	public interface IRideshareService
	{
		Task<RideshareResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		/// <summary><paramref name="portalUrl"/> is the portal's address as the request shows it, or null.</summary>
		Task<RideshareResult> CreateAsync(int companyId, int userId, RideshareReservationSaveDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<RideshareResult> UpdateAsync(int companyId, int userId, int id, RideshareReservationSaveDto request, string? portalUrl, CancellationToken cancellationToken);
		Task<RideshareResult> CancelAsync(int companyId, int userId, int id, string? version, CancellationToken cancellationToken);
		Task<RideshareResult> CheckOutAsync(int companyId, int userId, int id, RideshareCheckDto request, CancellationToken cancellationToken);
		Task<RideshareResult> CheckInAsync(int companyId, int userId, int id, RideshareCheckDto request, CancellationToken cancellationToken);
		Task<RideshareAssetResult> SaveAssetAsync(int companyId, int userId, int assetId, RideshareAssetSaveDto request, CancellationToken cancellationToken);
	}

	public sealed class RideshareService(IRepository repository, ICompanySettingsService settings, IRideshareReads reads, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IRideshareService
	{
		private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
		private static readonly string[] FuelNames = ["Empty", "¼", "½", "¾", "Full"];

		private DateTime Now() => time.GetUtcNow().UtcDateTime;

		private static RideshareResult Invalid(string field, string message) =>
			new(Status: StatusCodes.Status400BadRequest, Code: "ValidationFailed", Detail: "Check the entries.", Errors: new() { [field] = [message] });
		private static RideshareResult Conflict(string code, string detail) => new(Status: StatusCodes.Status409Conflict, Code: code, Detail: detail);
		private static readonly RideshareResult Missing = new(Status: StatusCodes.Status404NotFound, Code: "ReservationNotFound", Detail: "There is no such reservation.");
		private static readonly RideshareResult Changed = Conflict("ReservationChanged", "Someone else changed this reservation.");

		public async Task<RideshareResult> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var r = await Seen(reach).SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
			if (r == null) return Missing;
			var now = Now();
			var zoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken);
			var zone = AuditLogs.AuditLogRules.ZoneOf(zoneId);
			var row = (await RideshareCommon.RowsAsync(repository, companyId, [r], now, cancellationToken))[0];
			var inspections = await repository.GetQueryable<RideshareInspection>(i => i.ReservationId == id).AsNoTracking().OrderBy(i => i.KindId).ToListAsync(cancellationToken);
			var files = await repository.GetQueryable<RideshareFile>(f => f.ReservationId == id).AsNoTracking().OrderBy(f => f.Id).ToListAsync(cancellationToken);
			var issues = await repository.GetQueryable<RideshareIssue>(i => i.ReservationId == id).AsNoTracking().OrderBy(i => i.Id).ToListAsync(cancellationToken);
			var emails = await repository.GetQueryable<RideshareNotice>(n => n.ReservationId == id).AsNoTracking().OrderBy(n => n.DueDate).ThenBy(n => n.ReminderId)
				.ToListAsync(cancellationToken);
			var asset = await repository.GetQueryable<RideshareAsset>(a => a.CompanyAssetId == r.CompanyAssetId && a.CompanyId == companyId).AsNoTracking()
				.SingleOrDefaultAsync(cancellationToken);
			var outOfService = asset?.ModeId == RideshareMode.OutOfService
				|| (await RideshareCommon.OutOfServiceAsync(repository, companyId, cancellationToken)).Contains(r.CompanyAssetId);
			var names = await JobContacts.NamesAsync(repository,
				inspections.Select(i => i.UserId).Concat(emails.Select(e => e.DriverUserId)).Append(r.CreatedByUserId).Append(r.CanceledByUserId ?? r.CreatedByUserId), cancellationToken);

			var isOpen = r.StatusId is RideshareStatus.Reserved or RideshareStatus.CheckedOut;
			var boxes = isOpen ? await RideshareCommon.KeyBoxSerialsAsync(repository, [r.CompanyAssetId], cancellationToken) : [];
			var help = isOpen ? await repository.GetQueryable<RideshareBreakdownHelp>(h => h.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken) : null;

			return new(new RideshareReservationDto
			{
				KeyBoxSerial = boxes.GetValueOrDefault(r.CompanyAssetId), BreakdownWhatToDo = help?.WhatToDo,
				BreakdownContacts = help == null ? [] : await RideshareCommon.BreakdownContactsAsync(repository, companyId, cancellationToken),
				Id = row.Id, Number = row.Number, CompanyAssetId = row.CompanyAssetId, AssetCode = row.AssetCode, AssetName = row.AssetName, DriverUserId = row.DriverUserId,
				DriverName = row.DriverName, Start = row.Start, End = row.End, BusyFrom = row.BusyFrom, ReturnedDate = row.ReturnedDate, StatusId = row.StatusId,
				IsLate = row.IsLate, IsOverdue = row.IsOverdue, FuelOut = row.FuelOut, FuelIn = row.FuelIn, IssueCount = row.IssueCount,
				Version = WorkOrderRules.Version(r.LatestUpdate), Purpose = r.Purpose, TimeZoneId = zoneId,
				StartLocal = RideshareCommon.LocalText(r.StartDate, zone), EndLocal = RideshareCommon.LocalText(r.EndDate, zone),
				ParkingSpace = asset?.ParkingSpace, IsOutOfService = outOfService, OutDate = r.OutDate,
				CreatedBy = names.GetValueOrDefault(r.CreatedByUserId), CreationDate = r.CreationDate,
				CanceledBy = r.CanceledByUserId is { } by ? names.GetValueOrDefault(by) : null, CanceledDate = r.CanceledDate,
				Inspections = inspections.Select(i => new RideshareInspectionDto
				{
					KindId = i.KindId, Fuel = i.Fuel, OdometerMeters = i.OdometerMeters, PassedChecks = i.PassedChecks, Notes = i.Notes,
					By = names.GetValueOrDefault(i.UserId), Date = i.Date,
				}).ToList(),
				Files = files.Select(f => new RideshareFileDto { Id = f.Id, StageId = f.StageId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes }).ToList(),
				Issues = await RideshareCommon.IssuesAsync(repository, companyId, issues, now, cancellationToken),
				Emails = emails.Select(e => new RideshareEmailDto
				{
					Id = e.Id, ReminderId = e.ReminderId, DriverName = names.GetValueOrDefault(e.DriverUserId, ""), DueDate = e.DueDate, StatusId = e.EmailStatusId,
					EmailDate = e.EmailDate, Problem = e.Problem,
				}).ToList(),
			});
		}

		private sealed record Entry(DateTime Start, DateTime End, string? Purpose);

		/// <summary>The typed times as instants. A time the clock change skips is refused at its field.</summary>
		private static (Entry? Entry, RideshareResult? Refusal) Read(RideshareReservationSaveDto request, TimeZoneInfo zone)
		{
			var errors = new Dictionary<string, string[]>();
			var start = Instant("Start", request.Start);
			var end = Instant("End", request.End);
			var purpose = string.IsNullOrWhiteSpace(request.Purpose) ? null : request.Purpose.Trim();
			if (purpose?.Length > RideshareLimits.Purpose) errors["Purpose"] = [$"At most {RideshareLimits.Purpose} characters."];
			if (request.CompanyAssetId <= 0) errors["CompanyAssetId"] = ["Choose an asset."];
			if (request.DriverUserId <= 0) errors["DriverUserId"] = ["Choose a driver."];
			if (start != null && end != null && end <= start) errors["End"] = ["The return is after the pickup."];
			return errors.Count > 0
				? (null, new(Status: StatusCodes.Status400BadRequest, Code: "ValidationFailed", Detail: "Check the entries.", Errors: errors))
				: (new Entry(start!.Value, end!.Value, purpose), null);

			DateTime? Instant(string field, string? text)
			{
				if (!DateTime.TryParseExact(text, RideshareCommon.LocalFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) || local.Year is < 2000 or > 2200)
				{
					errors[field] = ["Enter a date and a time."];
					return null;
				}
				if (zone.IsInvalidTime(local))
				{
					errors[field] = ["That time does not exist on that day (the clock change)."];
					return null;
				}
				return TimeZoneInfo.ConvertTimeToUtc(local, zone);
			}
		}

		private Task LockAssetsAsync(int companyId, IEnumerable<int> assetIds, CancellationToken cancellationToken)
		{
			var ids = assetIds.Distinct().ToArray();
			return repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM rideshare_asset WHERE "CompanyId" = {companyId} AND "CompanyAssetId" = ANY({ids}) ORDER BY "CompanyAssetId" FOR UPDATE
				""").ToListAsync(cancellationToken);
		}

		/// <summary>The reservation, locked until the transaction ends, after the rows of its asset and of <paramref name="otherAsset"/>.</summary>
		/// <summary>The reservations of the vehicles the caller sees, and always those the caller drives.</summary>
		private IQueryable<RideshareReservation> Seen(api_server.OrgAccess.OrgReach reach) =>
			Seen(reach, RideshareCommon.Reservations(repository, reach.CompanyId));

		private IQueryable<RideshareReservation> Seen(api_server.OrgAccess.OrgReach reach, IQueryable<RideshareReservation> reservations) =>
			access.Records(reach, reservations, r => (int?)r.CompanyAssetId, ownerId: r => (int?)r.DriverUserId);

		private async Task<RideshareReservation?> LockAsync(int companyId, int userId, int id, int? otherAsset, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var assetId = await Seen(reach).Where(r => r.Id == id).Select(r => (int?)r.CompanyAssetId).SingleOrDefaultAsync(cancellationToken);
			if (assetId == null) return null;
			await LockAssetsAsync(companyId, [assetId.Value, otherAsset ?? assetId.Value], cancellationToken);
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM rideshare_reservation WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<RideshareReservation>(r => r.Id == id && r.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
		}

		/// <summary>The other reservation that holds the asset in that time, as an answer; null when there is none.</summary>
		private async Task<RideshareResult?> TakenAsync(int companyId, int assetId, int? id, DateTime from, DateTime to, TimeZoneInfo zone, CancellationToken cancellationToken)
		{
			var other = await RideshareCommon.Reservations(repository, companyId)
				.Where(r => r.CompanyAssetId == assetId && r.Id != id && (r.StatusId == RideshareStatus.Reserved || r.StatusId == RideshareStatus.CheckedOut)
					&& r.BusyFrom < to && r.EndDate > from)
				.OrderBy(r => r.BusyFrom).FirstOrDefaultAsync(cancellationToken);
			return other == null ? null : Conflict("AssetTaken",
				$"{RideshareCommon.Number(other.Number)} already has this asset from {When(other.BusyFrom, zone)} to {When(other.EndDate, zone)}.");
		}

		private static string When(DateTime utc, TimeZoneInfo zone) => RideshareCommon.Local(utc, zone).ToString("MMM d, h:mm tt", English);

		private async Task<RideshareResult?> OverdueAsync(int companyId, int assetId, DateTime now, CancellationToken cancellationToken)
		{
			var number = await RideshareCommon.Reservations(repository, companyId)
				.Where(r => r.CompanyAssetId == assetId && r.StatusId == RideshareStatus.CheckedOut && r.EndDate < now)
				.Select(r => (int?)r.Number).FirstOrDefaultAsync(cancellationToken);
			return number == null ? null : Conflict("AssetOverdue", $"{RideshareCommon.Number(number.Value)} is overdue. Check it in first.");
		}

		private async Task<bool> IsDriverAsync(api_server.OrgAccess.OrgReach reach, int driverId, CancellationToken cancellationToken) =>
			(await TrainingMembers.ListAsync(repository, reach.CompanyId, cancellationToken)).Any(m => m.UserId == driverId)
			&& await access.SeesPersonAsync(reach, driverId, cancellationToken);

		/// <summary>Refuses an asset that cannot be taken: not of the company, sold, out of service by the setting, or (for a newly chosen one) not included.</summary>
		private async Task<RideshareResult?> AssetAsync(int companyId, int userId, int assetId, bool newlyChosen, CancellationToken cancellationToken)
		{
			var sold = await RideshareCommon.Assets(repository, companyId).Where(a => a.Id == assetId).Select(a => (bool?)(a.StatusId == AssetStatus.Sold))
				.SingleOrDefaultAsync(cancellationToken);
			var mode = await repository.GetQueryable<RideshareAsset>(a => a.CompanyAssetId == assetId && a.CompanyId == companyId).AsNoTracking()
				.Select(a => (short?)a.ModeId).SingleOrDefaultAsync(cancellationToken) ?? RideshareMode.Exclude;
			// A newly chosen asset outside the caller's level answers like one that does not exist.
			if (newlyChosen && !await access.SeesVehicleAsync(await access.ReachAsync(companyId, userId, cancellationToken), assetId, cancellationToken)) sold = null;
			if (sold != false) return Invalid("CompanyAssetId", "Choose an asset.");
			if (mode == RideshareMode.OutOfService) return Invalid("CompanyAssetId", "This asset is out of service for rideshare.");
			return newlyChosen && mode != RideshareMode.Include ? Invalid("CompanyAssetId", "This asset is not shared.") : null;
		}

		private async Task SavePortalUrlAsync(int companyId, string? portalUrl, CancellationToken cancellationToken)
		{
			if (portalUrl == null) return;
			var row = await repository.GetQueryable<RideshareSettings>(s => s.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
			if (row == null) repository.Create(new RideshareSettings { CompanyId = companyId, PortalUrl = portalUrl });
			else row.PortalUrl = portalUrl;
		}

		/// <summary>
		/// Runs a change; the database's own refusals of a double booking become the same answers as the checks. <paramref name="taken"/> names the other
		/// reservation after the database refused the time.
		/// </summary>
		private async Task<RideshareResult> RunAsync(int companyId, int userId, Func<Task<(RideshareResult Result, bool Commit, int Id)>> work, CancellationToken cancellationToken,
			Func<Task<RideshareResult?>>? taken = null)
		{
			try
			{
				var (result, id) = await StockTransactions.RunAsync(repository, async () =>
				{
					var (answer, commit, rowId) = await work();
					return ((answer, rowId), commit);
				}, cancellationToken);
				repository.DbContext.ChangeTracker.Clear();
				return result.Code == null ? await GetAsync(companyId, userId, id, cancellationToken) : result;
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.UniqueViolation } pg)
			{
				repository.DbContext.ChangeTracker.Clear();
				// The other one is committed by now; should it be gone again already, the answer stays without its number.
				if (pg.ConstraintName == "EX_rideshare_reservation_Busy")
					return (taken == null ? null : await taken()) ?? Conflict("AssetTaken", "Another reservation already has this asset in that time.");
				if (pg.ConstraintName == "IX_rideshare_reservation_Out") return Conflict("AssetOut", "This asset is checked out on another reservation.");
				throw;
			}
		}

		public async Task<RideshareResult> CreateAsync(int companyId, int userId, RideshareReservationSaveDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var zone = await RideshareCommon.ZoneAsync(settings, companyId, cancellationToken);
			var (entry, refusal) = Read(request, zone);
			if (refusal != null) return refusal;

			return await RunAsync(companyId, userId, async () =>
			{
				var now = Now();
				await LockAssetsAsync(companyId, [request.CompanyAssetId], cancellationToken);
				var no = await AssetAsync(companyId, userId, request.CompanyAssetId, true, cancellationToken)
					?? (await IsDriverAsync(await access.ReachAsync(companyId, userId, cancellationToken), request.DriverUserId, cancellationToken) ? null : Invalid("DriverUserId", "Choose an active member of the company."))
					?? (entry!.End <= now ? Invalid("End", "The return is after now.") : null)
					?? (RideshareCommon.Today(entry.Start, zone) < RideshareCommon.Today(now, zone) ? Invalid("Start", "The pickup is not before today.") : null)
					?? await OverdueAsync(companyId, request.CompanyAssetId, now, cancellationToken)
					?? await TakenAsync(companyId, request.CompanyAssetId, null, entry.Start, entry.End, zone, cancellationToken);
				if (no != null) return (no, false, 0);

				await RideshareCommon.CompanyLockAsync(repository, companyId, cancellationToken);
				var last = await RideshareCommon.Reservations(repository, companyId).MaxAsync(r => (int?)r.Number, cancellationToken) ?? RideshareLimits.FirstNumber - 1;
				var row = new RideshareReservation
				{
					CompanyId = companyId, Number = last + 1, CompanyAssetId = request.CompanyAssetId, DriverUserId = request.DriverUserId, StartDate = entry!.Start,
					EndDate = entry.End, BusyFrom = entry.Start, Purpose = entry.Purpose, StatusId = RideshareStatus.Reserved, CreatedByUserId = userId, CreationDate = now,
				};
				repository.Create(row);
				await SavePortalUrlAsync(companyId, portalUrl, cancellationToken);
				await repository.SaveAsync(cancellationToken);
				await RideshareNotices.PlanAsync(repository, row, true, now, cancellationToken);
				await repository.SaveAsync(cancellationToken);
				return (new RideshareResult(), true, row.Id);
			}, cancellationToken, () => TakenAsync(companyId, request.CompanyAssetId, null, entry!.Start, entry.End, zone, cancellationToken));
		}

		public async Task<RideshareResult> UpdateAsync(int companyId, int userId, int id, RideshareReservationSaveDto request, string? portalUrl, CancellationToken cancellationToken)
		{
			var zone = await RideshareCommon.ZoneAsync(settings, companyId, cancellationToken);
			var (entry, refusal) = Read(request, zone);
			if (refusal != null) return refusal;

			return await RunAsync(companyId, userId, async () =>
			{
				var now = Now();
				var row = await LockAsync(companyId, userId, id, request.CompanyAssetId, cancellationToken);
				if (row == null) return (Missing, false, id);
				if (WorkOrderRules.Version(row.LatestUpdate) != request.Version?.Trim()) return (Changed, false, id);
				if (row.StatusId != RideshareStatus.Reserved) return (Conflict("NotReserved", "Only a reserved reservation can be changed."), false, id);

				// The same minute as typed is the same time, also in the hour that a clock change repeats.
				var start = request.Start == RideshareCommon.LocalText(row.StartDate, zone) ? row.StartDate : entry!.Start;
				var end = request.End == RideshareCommon.LocalText(row.EndDate, zone) ? row.EndDate : entry!.End;
				var newAsset = request.CompanyAssetId != row.CompanyAssetId;
				var moved = start != row.StartDate || end != row.EndDate;
				var newDriver = request.DriverUserId != row.DriverUserId;
				var no = newAsset || moved
					? await AssetAsync(companyId, userId, request.CompanyAssetId, newAsset, cancellationToken)
						?? (end <= now ? Invalid("End", "The return is after now.") : null)
						?? (start != row.StartDate && RideshareCommon.Today(start, zone) < RideshareCommon.Today(now, zone) ? Invalid("Start", "The pickup is not before today.") : null)
						?? await TakenAsync(companyId, request.CompanyAssetId, id, start, end, zone, cancellationToken)
					: null;
				no ??= newDriver && !await IsDriverAsync(await access.ReachAsync(companyId, userId, cancellationToken), request.DriverUserId, cancellationToken) ? Invalid("DriverUserId", "Choose an active member of the company.") : null;
				no ??= await OverdueAsync(companyId, request.CompanyAssetId, now, cancellationToken);
				if (no != null) return (no, false, id);
				var reach = await access.ReachAsync(companyId, userId, cancellationToken);
				if (!reach.IsAll && (newAsset || newDriver))
				{
					// The area's rule on the values the save would leave: nothing is written that takes the reservation out of the caller's level.
					var after = RideshareCommon.Reservations(repository, companyId).Where(r => r.Id == id)
						.Select(r => new RideshareReservation { CompanyAssetId = request.CompanyAssetId, DriverUserId = request.DriverUserId });
					if (!await Seen(reach, after).AnyAsync(cancellationToken)) return (Invalid(newDriver ? "DriverUserId" : "CompanyAssetId", "Choose a vehicle or person of your level, or leave this as it is."), false, id);
				}

				(row.CompanyAssetId, row.DriverUserId, row.StartDate, row.EndDate, row.BusyFrom, row.Purpose) =
					(request.CompanyAssetId, request.DriverUserId, start, end, start, entry!.Purpose);
				await RideshareCommon.CompanyLockAsync(repository, companyId, cancellationToken);
				await SavePortalUrlAsync(companyId, portalUrl, cancellationToken);
				await repository.SaveAsync(cancellationToken);
				await RideshareNotices.PlanAsync(repository, row, newDriver, now, cancellationToken);
				await repository.SaveAsync(cancellationToken);
				return (new RideshareResult(), true, id);
			}, cancellationToken, () => TakenAsync(companyId, request.CompanyAssetId, id, entry!.Start, entry.End, zone, cancellationToken));
		}

		public Task<RideshareResult> CancelAsync(int companyId, int userId, int id, string? version, CancellationToken cancellationToken) => RunAsync(companyId, userId, async () =>
		{
			var row = await LockAsync(companyId, userId, id, null, cancellationToken);
			if (row == null) return (Missing, false, id);
			if (WorkOrderRules.Version(row.LatestUpdate) != version?.Trim()) return (Changed, false, id);
			if (row.StatusId != RideshareStatus.Reserved) return (Conflict("NotReserved", "Only a reserved reservation can be cancelled."), false, id);
			(row.StatusId, row.CanceledByUserId, row.CanceledDate) = (RideshareStatus.Canceled, userId, Now());
			await RideshareNotices.CancelAsync(repository, id, "The reservation was cancelled.", cancellationToken);
			await repository.SaveAsync(cancellationToken);
			return (new RideshareResult(), true, id);
		}, cancellationToken);

		/// <summary>The entries of an inspection.</summary>
		private static Dictionary<string, string[]> Check(RideshareCheckDto request)
		{
			var errors = new Dictionary<string, string[]>();
			if (request.Fuel is not (>= 0 and <= RideshareLimits.FullFuel)) errors["Fuel"] = ["Choose the fuel level."];
			if (request.OdometerMeters is { } meters && !(meters >= 0 && meters <= 1e10)) errors["OdometerMeters"] = ["Enter the odometer as a number that is not negative."];
			if (request.PassedChecks?.Any(c => c is < 1 or > RideshareLimits.Checks) == true) errors["PassedChecks"] = ["There is no such point."];
			if (request.Notes?.Trim().Length > RideshareLimits.Notes) errors["Notes"] = [$"At most {RideshareLimits.Notes} characters."];
			return errors;
		}

		private RideshareInspection Inspection(int id, short kind, int userId, RideshareCheckDto request, DateTime now) => new()
		{
			ReservationId = id, KindId = kind, Fuel = request.Fuel!.Value, OdometerMeters = request.OdometerMeters,
			PassedChecks = (request.PassedChecks ?? []).Distinct().Order().ToArray(), Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
			UserId = userId, Date = now,
		};

		private Task<bool> HasPhotoAsync(int id, short stage, CancellationToken cancellationToken) =>
			repository.GetQueryable<RideshareFile>(f => f.ReservationId == id && f.StageId == stage).AnyAsync(cancellationToken);

		public async Task<RideshareResult> CheckOutAsync(int companyId, int userId, int id, RideshareCheckDto request, CancellationToken cancellationToken)
		{
			var errors = Check(request);
			if (errors.Count > 0) return new(Status: StatusCodes.Status400BadRequest, Code: "ValidationFailed", Detail: "Check the entries.", Errors: errors);
			var zone = await RideshareCommon.ZoneAsync(settings, companyId, cancellationToken);

			(int Asset, DateTime From, DateTime To) wanted = default;
			return await RunAsync(companyId, userId, async () =>
			{
				var now = Now();
				var row = await LockAsync(companyId, userId, id, null, cancellationToken);
				if (row == null) return (Missing, false, id);
				if (WorkOrderRules.Version(row.LatestUpdate) != request.Version?.Trim()) return (Changed, false, id);
				if (row.StatusId != RideshareStatus.Reserved) return (Conflict("NotReserved", "Only a reserved reservation can be checked out."), false, id);
				if (row.EndDate <= now) return (Conflict("ReturnTimePassed", "The return time has passed. Change the reservation first."), false, id);

				var other = await RideshareCommon.Reservations(repository, companyId)
					.Where(r => r.CompanyAssetId == row.CompanyAssetId && r.StatusId == RideshareStatus.CheckedOut).Select(r => (int?)r.Number).FirstOrDefaultAsync(cancellationToken);
				if (other != null) return (Conflict("AssetOut", $"The asset is still out on {RideshareCommon.Number(other.Value)}. Check it in first."), false, id);
				var sold = await RideshareCommon.Assets(repository, companyId).AnyAsync(a => a.Id == row.CompanyAssetId && a.StatusId == AssetStatus.Sold, cancellationToken);
				if (sold) return (Conflict("AssetSold", "This asset was sold."), false, id);
				var mode = await repository.GetQueryable<RideshareAsset>(a => a.CompanyAssetId == row.CompanyAssetId && a.CompanyId == companyId).AsNoTracking()
					.Select(a => (short?)a.ModeId).SingleOrDefaultAsync(cancellationToken);
				if (mode == RideshareMode.OutOfService || (await RideshareCommon.OutOfServiceAsync(repository, companyId, cancellationToken)).Contains(row.CompanyAssetId))
					return (Conflict("AssetOutOfService", "This asset is out of service."), false, id);
				if (!await HasPhotoAsync(id, RideshareStage.Out, cancellationToken)) return (Invalid("Files", "Add at least one photo."), false, id);

				var from = now < row.StartDate ? now : row.StartDate;
				wanted = (row.CompanyAssetId, from, row.EndDate);
				var taken = await TakenAsync(companyId, row.CompanyAssetId, id, from, row.EndDate, zone, cancellationToken);
				if (taken != null) return (taken, false, id);

				(row.StatusId, row.OutDate, row.BusyFrom) = (RideshareStatus.CheckedOut, now, from);
				repository.Create(Inspection(id, RideshareStage.Out, userId, request, now));
				await RideshareNotices.CancelAsync(repository, id, "The asset was already picked up.", cancellationToken, RideshareReminder.Pickup, RideshareReminder.KeyPickup);
				await repository.SaveAsync(cancellationToken);
				return (new RideshareResult(), true, id);
			}, cancellationToken, () => TakenAsync(companyId, wanted.Asset, id, wanted.From, wanted.To, zone, cancellationToken));
		}

		public async Task<RideshareResult> CheckInAsync(int companyId, int userId, int id, RideshareCheckDto request, CancellationToken cancellationToken)
		{
			var errors = Check(request);
			var text = request.IssueText?.Trim();
			if (text?.Length > RideshareLimits.Issue) errors["IssueText"] = [$"At most {RideshareLimits.Issue} characters."];
			if (!string.IsNullOrEmpty(text) && request.IssueKindId is not (>= RideshareIssueKind.Damage and <= RideshareIssueKind.Other)) errors["IssueKindId"] = ["Choose the issue type."];
			if (errors.Count > 0) return new(Status: StatusCodes.Status400BadRequest, Code: "ValidationFailed", Detail: "Check the entries.", Errors: errors);

			return await RunAsync(companyId, userId, async () =>
			{
				var now = Now();
				var row = await LockAsync(companyId, userId, id, null, cancellationToken);
				if (row == null) return (Missing, false, id);
				if (WorkOrderRules.Version(row.LatestUpdate) != request.Version?.Trim()) return (Changed, false, id);
				if (row.StatusId != RideshareStatus.CheckedOut) return (Conflict("NotCheckedOut", "Only a checked out reservation can be checked in."), false, id);
				var atPickup = await repository.GetQueryable<RideshareInspection>(i => i.ReservationId == id && i.KindId == RideshareStage.Out).AsNoTracking()
					.Select(i => i.OdometerMeters).SingleOrDefaultAsync(cancellationToken);
				// Half a metre: the same reading converted twice from the user's unit.
				if (request.OdometerMeters is { } meters && atPickup is { } before && meters < before - 0.5)
					return (Invalid("OdometerMeters", "The odometer is lower than at pickup."), false, id);
				if (!await HasPhotoAsync(id, RideshareStage.In, cancellationToken)) return (Invalid("Files", "Add at least one photo."), false, id);

				(row.StatusId, row.ReturnedDate, row.IsLate) = (RideshareStatus.Returned, now, now > row.EndDate);
				repository.Create(Inspection(id, RideshareStage.In, userId, request, now));
				if (request.Fuel < RideshareLimits.FullFuel - 1)
					repository.Create(new RideshareIssue { ReservationId = id, KindId = RideshareIssueKind.Fuel, Text = $"Returned at {FuelNames[request.Fuel!.Value].ToLowerInvariant()} tank", UserId = userId, Date = now });
				if (!string.IsNullOrEmpty(text))
					repository.Create(new RideshareIssue { ReservationId = id, KindId = request.IssueKindId!.Value, Text = text, UserId = userId, Date = now });
				await RideshareNotices.CancelAsync(repository, id, "The asset was already returned.", cancellationToken);
				await repository.SaveAsync(cancellationToken);
				return (new RideshareResult(), true, id);
			}, cancellationToken);
		}

		public async Task<RideshareAssetResult> SaveAssetAsync(int companyId, int userId, int assetId, RideshareAssetSaveDto request, CancellationToken cancellationToken)
		{
			var parking = string.IsNullOrWhiteSpace(request.ParkingSpace) ? null : request.ParkingSpace.Trim();
			var errors = new Dictionary<string, string[]>();
			if (request.ModeId is < RideshareMode.Exclude or > RideshareMode.OutOfService) errors["ModeId"] = ["Choose one of the settings."];
			if (parking?.Length > RideshareLimits.Parking) errors["ParkingSpace"] = [$"At most {RideshareLimits.Parking} characters."];
			if (errors.Count > 0) return new(Status: StatusCodes.Status400BadRequest, Code: "ValidationFailed", Detail: "Check the entries.", Errors: errors);
			var changed = new RideshareAssetResult(Status: StatusCodes.Status409Conflict, Code: "AssetChanged", Detail: "Someone else changed this asset.");

			RideshareAssetResult? refusal;
			try
			{
				refusal = await StockTransactions.RunAsync<RideshareAssetResult?>(repository, async () =>
				{
					if (!await access.Vehicles(await access.ReachAsync(companyId, userId, cancellationToken), RideshareCommon.Assets(repository, companyId)).AnyAsync(a => a.Id == assetId && a.StatusId != AssetStatus.Sold, cancellationToken))
						return (new(Status: StatusCodes.Status404NotFound, Code: "AssetNotFound", Detail: "There is no such asset."), false);
					await LockAssetsAsync(companyId, [assetId], cancellationToken);
					var row = await repository.GetQueryable<RideshareAsset>(a => a.CompanyAssetId == assetId && a.CompanyId == companyId).AsTracking()
						.SingleOrDefaultAsync(cancellationToken);
					if ((row == null ? null : WorkOrderRules.Version(row.LatestUpdate)) != (string.IsNullOrWhiteSpace(request.Version) ? null : request.Version.Trim())) return (changed, false);

					if (!request.Confirmed && request.ModeId != RideshareMode.Include && request.ModeId != (row?.ModeId ?? RideshareMode.Exclude))
					{
						var now = Now();
						var coming = await RideshareCommon.Reservations(repository, companyId)
							.Where(r => r.CompanyAssetId == assetId && r.StatusId == RideshareStatus.Reserved && r.EndDate > now)
							.OrderBy(r => r.StartDate).ToListAsync(cancellationToken);
						if (coming.Count > 0)
						{
							return (new(Status: StatusCodes.Status409Conflict, Code: "ComingReservations", Detail: "This asset has coming reservations. They stay.",
								Coming: await RideshareCommon.RowsAsync(repository, companyId, coming, now, cancellationToken),
								TimeZoneId: await settings.GetTimeZoneIdAsync(companyId, cancellationToken)), false);
						}
					}
					if (row == null) repository.Create(new RideshareAsset { CompanyId = companyId, CompanyAssetId = assetId, ModeId = request.ModeId, ParkingSpace = parking });
					else (row.ModeId, row.ParkingSpace) = (request.ModeId, parking);
					await repository.SaveAsync(cancellationToken);
					return (null, true);
				}, cancellationToken);
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
			{
				refusal = changed;
			}
			repository.DbContext.ChangeTracker.Clear();
			return refusal ?? new((await reads.AssetsAsync(companyId, userId, assetId, cancellationToken)).Items.Single());
		}
	}
}
