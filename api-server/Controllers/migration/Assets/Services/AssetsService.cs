using api_server.FleetManagement;
using api_server.OrgAccess;
using api_server.OrgAssets;
using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.Gps;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace api_server.Assets
{
	public enum AssetOutcome
	{
		Done,
		/// <summary>No such asset in the caller's company. 404 <c>AssetNotFound</c>.</summary>
		NotFound,
		/// <summary>The device is not a device of the company, or is not Active / MobileLogOutInactive (the set the fleet list shows). 400, field GpsDeviceId.</summary>
		GpsDeviceNotFound,
		/// <summary>Another asset holds the device. 409, field GpsDeviceId.</summary>
		GpsDeviceTaken,
		/// <summary>The branch is not a unit of the company. 400, field OrgUnitId.</summary>
		OrgUnitNotFound,
		/// <summary>The unit is not Branch level. 400, field OrgUnitId.</summary>
		OrgUnitNotBranch,
		/// <summary>A new or changed branch is inactive (an unchanged inactive branch may stay). 400, field OrgUnitId.</summary>
		OrgUnitInactive,
		/// <summary>The driver is not an active member of the company. 400, field DriverUserId.</summary>
		UserNotMember,
		/// <summary>A warranty id sent in <c>Warranties</c> is not one of this asset's warranties (any id on create). 400, field <c>Warranties[i].Id</c>.</summary>
		WarrantyNotFound,
		/// <summary>The asset has an active loan (step 7), so its branch cannot be changed until it is returned. 409 <c>AssetOnLoan</c>, field OrgUnitId.</summary>
		OnLoan,
		/// <summary>Another asset of the company has the code. 409 <c>AssetCodeTaken</c>, field AssetCode.</summary>
		CodeTaken,
		/// <summary>The row changed while it was being saved. 409 <c>AssetChanged</c>.</summary>
		Changed,
		/// <summary>The fleet group is not one of the company. 400 <c>FleetGroupNotFound</c>, field FleetGroupId.</summary>
		FleetGroupNotFound,
	}

	public sealed record AssetResult<T>(AssetOutcome Outcome, T? Value = default, string? Message = null, string? Field = null)
	{
		public static AssetResult<T> Ok(T value) => new(AssetOutcome.Done, value);
		public static AssetResult<T> Fail(AssetOutcome outcome, string? message = null, string? field = null) => new(outcome, default, message, field);
	}

	public interface IAssetsService
	{
		/// <summary>The assets within the caller's level (Sold included), newest first, with branch, device and driver names. One query.</summary>
		Task<List<AssetListDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>The full record with its accessories; null when the asset does not exist or is not in <paramref name="companyId"/>.</summary>
		Task<AssetDto?> GetAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken);

		/// <summary>The number of assets per status, sold ones left out (the cards of the inventory).</summary>
		Task<Dictionary<short, int>> StatusCountsAsync(int companyId, int userId, CancellationToken cancellationToken);

		/// <summary>Creates an asset. Fails with GpsDeviceNotFound, OrgUnitNotFound, OrgUnitNotBranch, OrgUnitInactive, UserNotMember, then CodeTaken or GpsDeviceTaken.</summary>
		Task<AssetResult<AssetDto>> CreateAsync(int companyId, int userId, AssetCreateDto request, CancellationToken cancellationToken);

		/// <summary>Changes the fields that are set. NotFound for an unknown id or another company's asset; the link rules apply to a new or changed device, branch or driver only.</summary>
		Task<AssetResult<AssetDto>> PatchAsync(int companyId, int userId, int assetId, AssetPatchDto request, CancellationToken cancellationToken);

		/// <summary>Adds the good rows of a CSV file in one transaction and names the others. Changed when another user took one of the codes meanwhile: nothing is saved then.</summary>
		Task<AssetResult<AssetImportResultDto>> ImportAsync(int companyId, int userId, AssetImportDto request, CancellationToken cancellationToken);
	}

	/// <summary>
	/// The asset registry of a company. One row per write, so the unique indexes (code, device) decide races; only a write that sets or changes the branch runs under the company's
	/// org write lock (through <see cref="IOrgAssetsService"/>), so a concurrent unit delete or re-level and the asset write each see the other's committed result. Foreign keys and
	/// the indexes are the backstop for anything that writes around the service.
	/// </summary>
	public sealed partial class AssetsService : IAssetsService
	{
		private readonly IRepository mRepository;
		private readonly IOrgAssetsService mOrgAssets;
		private readonly IAssetWarrantiesService mWarranties;

		private readonly IFleetGroupsService mGroups;
		private readonly IOrgAccessService mAccess;

		private const string OutsideUnit = "Choose a branch or department of your level.";

		public AssetsService(IRepository repository, IOrgAssetsService orgAssets, IAssetWarrantiesService warranties, IFleetGroupsService groups, IOrgAccessService access)
		{
			mAccess = access;
			mGroups = groups;
			mRepository = repository;
			mOrgAssets = orgAssets;
			mWarranties = warranties;
		}

		public async Task<List<AssetListDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			// One statement: the asset left-joined to its branch, device, driver and the driver's membership (unique per user and company).
			var rows = await (from a in mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId)).AsNoTracking()
				join u in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on a.OrgUnitId equals (int?)u.Id into units
				from u in units.DefaultIfEmpty()
				join g in mRepository.GetQueryable<GpsDevice>(g => g.CompanyId == companyId).AsNoTracking() on a.GpsDeviceId equals (int?)g.Id into devices
				from g in devices.DefaultIfEmpty()
				join d in mRepository.GetQueryable<User>().AsNoTracking() on a.DriverUserId equals (int?)d.Id into drivers
				from d in drivers.DefaultIfEmpty()
				join m in mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId).AsNoTracking() on a.DriverUserId equals (int?)m.UserId into members
				from m in members.DefaultIfEmpty()
				// The active loan (mixed area OrgAssets): at most one per asset (filtered unique index), so the join cannot duplicate an asset.
				join l in mOrgAssets.ActiveLoans(companyId) on a.Id equals l.AssetId into loans
				from l in loans.DefaultIfEmpty()
				// At most one group per asset (unique index).
				join gl in mRepository.GetQueryable<FleetGroup2CompanyAsset>().AsNoTracking() on a.Id equals gl.CompanyAssetId into links
				from gl in links.DefaultIfEmpty()
				join fg in mRepository.GetQueryable<FleetGroup>(x => x.CompanyId == companyId).AsNoTracking() on gl.FleetGroupId equals fg.Id into groups
				from fg in groups.DefaultIfEmpty()
				orderby a.Id descending
				select new
				{
					a.Id, a.AssetCode, a.AssetTypeId, a.StatusId, a.OwnershipId, a.Year, a.Make, a.Model, a.BodyType, a.Vin, a.AcquisitionCost, a.MonthlyPayment, a.MonthlyLeasePayment, a.StateId, a.PhotoFileName,
					a.OrgUnitId, OrgUnitName = u == null ? null : u.Name,
					a.GpsDeviceId, DeviceName = g == null ? null : g.Name, DeviceSerial = g == null ? null : g.SerialNumber,
					a.DriverUserId, DriverName = d == null ? null : d.DisplayName,
					OnLoanToName = l == null ? null : l.ToOrgUnitName, OnLoanUntil = l == null ? (DateOnly?)null : l.Until,
					FleetGroupId = fg == null ? (int?)null : fg.Id, FleetGroupName = fg == null ? null : fg.Name,
					// The member rule of step 6 (Active or WithOtherCompany, and the user Active), as OrgAssignmentsService.Members.
					DriverIsActive = d != null && m != null && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany) && d.StatusId == UserStatus.Active,
				}).ToListAsync(cancellationToken);
			// Warranty summary: one statement for the limits and one for the device readings of the assets that have a meter limit; computed in memory.
			var summaries = await mWarranties.SummariesAsync(companyId, cancellationToken);
			return rows.Select(r => new AssetListDto
			{
				Id = r.Id, AssetCode = r.AssetCode, AssetTypeId = r.AssetTypeId, StatusId = r.StatusId, OwnershipId = r.OwnershipId, Year = r.Year, Make = r.Make, Model = r.Model,
				BodyType = r.BodyType, Vin = r.Vin, AcquisitionCost = r.AcquisitionCost, MonthlyPayment = r.MonthlyPayment, MonthlyLeasePayment = r.MonthlyLeasePayment, StateId = r.StateId, PhotoKey = AssetPhotos.Key(r.PhotoFileName), FleetGroupId = r.FleetGroupId, FleetGroupName = r.FleetGroupName, OrgUnitId = r.OrgUnitId, OrgUnitName = r.OrgUnitName,
				GpsDeviceId = r.GpsDeviceId, GpsDeviceName = r.GpsDeviceId == null || r.DeviceSerial == null ? null : DeviceName(r.DeviceName, r.DeviceSerial), GpsDeviceSerial = r.DeviceSerial,
				DriverUserId = r.DriverUserId, DriverName = r.DriverName, DriverIsActive = r.DriverIsActive, OnLoanToName = r.OnLoanToName, OnLoanUntil = r.OnLoanUntil,
				WarrantyCount = summaries.TryGetValue(r.Id, out var ws) ? ws.Count : 0, WarrantyStatusId = summaries.TryGetValue(r.Id, out var ws2) ? ws2.StatusId : null,
			}).ToList();
		}

		public async Task<Dictionary<short, int>> StatusCountsAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			return await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold)).AsNoTracking()
				.GroupBy(a => a.StatusId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
		}

		public async Task<AssetDto?> GetAsync(int companyId, int userId, int assetId, CancellationToken cancellationToken)
		{
			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			var row = await (from a in mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.Id == assetId)).AsNoTracking()
				join u in mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking() on a.OrgUnitId equals (int?)u.Id into units
				from u in units.DefaultIfEmpty()
				join g in mRepository.GetQueryable<GpsDevice>(g => g.CompanyId == companyId).AsNoTracking() on a.GpsDeviceId equals (int?)g.Id into devices
				from g in devices.DefaultIfEmpty()
				join d in mRepository.GetQueryable<User>().AsNoTracking() on a.DriverUserId equals (int?)d.Id into drivers
				from d in drivers.DefaultIfEmpty()
				join m in mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId).AsNoTracking() on a.DriverUserId equals (int?)m.UserId into members
				from m in members.DefaultIfEmpty()
				select new
				{
					Asset = a,
					OrgUnitName = u == null ? null : u.Name,
					DeviceName = g == null ? null : g.Name, DeviceSerial = g == null ? null : g.SerialNumber,
					DriverName = d == null ? null : d.DisplayName,
					DriverIsActive = d != null && m != null && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany) && d.StatusId == UserStatus.Active,
				}).FirstOrDefaultAsync(cancellationToken);
			if (row == null) return null;
			var accessories = await mRepository.GetQueryable<CompanyAssetAccessory>(x => x.AssetId == assetId).AsNoTracking().OrderBy(x => x.Id).Select(x => x.Name).ToListAsync(cancellationToken);
			var group = await (from l in mRepository.GetQueryable<FleetGroup2CompanyAsset>(l => l.CompanyAssetId == assetId).AsNoTracking()
				join g in mRepository.GetQueryable<FleetGroup>(g => g.CompanyId == companyId).AsNoTracking() on l.FleetGroupId equals g.Id
				select new { g.Id, g.Name }).FirstOrDefaultAsync(cancellationToken);
			var dto = new AssetDto
			{
				FleetGroupId = group?.Id,
				FleetGroupName = group?.Name,
				OrgUnitName = row.OrgUnitName,
				GpsDeviceName = row.DeviceSerial == null ? null : DeviceName(row.DeviceName, row.DeviceSerial),
				GpsDeviceSerial = row.DeviceSerial,
				DriverName = row.DriverName,
				DriverIsActive = row.DriverIsActive,
				Accessories = accessories,
				Warranties = await mWarranties.ForAssetAsync(companyId, row.Asset, cancellationToken),
			};
			AssetFieldMap.CopyTo(dto, row.Asset);
			return dto;
		}

		public async Task<AssetResult<AssetDto>> CreateAsync(int companyId, int userId, AssetCreateDto request, CancellationToken cancellationToken)
		{
			var code = AssetRules.NormalizeCode(request.AssetCode);
			var outcome = AssetOutcome.Done;
			var newId = 0;
			string? badField = null;
			string? message = null;
			// With a group the asset and its link are two writes, so they need the lock's transaction too.
			var result = await WriteAsync(companyId, request.OrgUnitId != null || request.FleetGroupId != null, async () =>
			{
				var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
				// 400s in form order (device, branch, driver), then the 409s.
				if (request.GpsDeviceId is { } deviceId && !await DeviceUsableAsync(reach, deviceId, cancellationToken)) { outcome = AssetOutcome.GpsDeviceNotFound; return false; }
				// A limited person cannot place an asset outside their level, and one without a unit is outside it.
				if (!reach.IsAll && !reach.SeesUnit(request.OrgUnitId)) { outcome = AssetOutcome.OrgUnitNotFound; message = request.OrgUnitId == null ? OutsideUnit : null; return false; }
				if (request.OrgUnitId is { } unitId && BranchOutcome(await mOrgAssets.CheckBranchAsync(companyId, unitId, true, cancellationToken)) is { } branchProblem) { outcome = branchProblem; return false; }
				if (request.DriverUserId is { } driverId && !(await IsActiveMemberAsync(companyId, driverId, cancellationToken) && await mAccess.SeesPersonAsync(reach, driverId, cancellationToken))) { outcome = AssetOutcome.UserNotMember; return false; }
				if (request.FleetGroupId is { } groupId && !await GroupExistsAsync(reach, groupId, cancellationToken)) { outcome = AssetOutcome.FleetGroupNotFound; return false; }
				// A new asset has no warranty rows: any id is unknown.
				if (request.Warranties is { } wanted && await mWarranties.CheckAsync(null, wanted, true, cancellationToken) is { } badIndex) { outcome = AssetOutcome.WarrantyNotFound; badField = $"Warranties[{badIndex}].Id"; return false; }
				if (await mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.AssetCode == code).AsNoTracking().AnyAsync(cancellationToken)) { outcome = AssetOutcome.CodeTaken; return false; }
				if (request.GpsDeviceId is { } held && await mRepository.GetQueryable<CompanyAsset>(a => a.GpsDeviceId == held).AsNoTracking().AnyAsync(cancellationToken)) { outcome = AssetOutcome.GpsDeviceTaken; return false; }

				var asset = NewAsset(companyId, request);
				foreach (var name in AssetRules.CleanNames(request.Accessories)) asset.Accessories.Add(new CompanyAssetAccessory { Name = name });
				if (request.Warranties is { } list) mWarranties.Apply(asset, list);
				mRepository.Create(asset);
				await mRepository.SaveAsync(cancellationToken);
				newId = asset.Id;
				if (request.FleetGroupId is { } group && await mGroups.AssignAsync(companyId, userId, group, newId, cancellationToken) != FleetGroupOutcome.Done) { outcome = AssetOutcome.FleetGroupNotFound; return false; }
				return true;
			}, cancellationToken);
			if (result != null) return AssetResult<AssetDto>.Fail(result.Value);
			if (outcome != AssetOutcome.Done) return AssetResult<AssetDto>.Fail(outcome, message, badField);
			var dto = await GetAsync(companyId, userId, newId, cancellationToken);
			return dto == null ? AssetResult<AssetDto>.Fail(AssetOutcome.Changed) : AssetResult<AssetDto>.Ok(dto);
		}

		public async Task<AssetResult<AssetDto>> PatchAsync(int companyId, int userId, int assetId, AssetPatchDto request, CancellationToken cancellationToken)
		{
			var outcome = AssetOutcome.Done;
			string? badField = null;
			string? message = null;
			// Locked whenever a branch is sent, null included (conservative: also when it equals the stored one): a branch change is refused during a loan (step 7), and a lend of the same asset must be serialised with it.
			var needsLock = request.OrgUnitId.IsSet || request.FleetGroupId.IsSet;
			var result = await WriteAsync(companyId, needsLock, async () =>
			{
				var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
				var asset = await mAccess.Vehicles(reach, mRepository.GetQueryable<CompanyAsset>(a => a.Id == assetId && a.CompanyId == companyId)).Include(a => a.Accessories).FirstOrDefaultAsync(cancellationToken);
				if (asset == null) { outcome = AssetOutcome.NotFound; return false; }

				var newDevice = request.GpsDeviceId.IsSet ? request.GpsDeviceId.Value : asset.GpsDeviceId;
				var newUnit = request.OrgUnitId.IsSet ? request.OrgUnitId.Value : asset.OrgUnitId;
				var newDriver = request.DriverUserId.IsSet ? request.DriverUserId.Value : asset.DriverUserId;
				var newCode = request.AssetCode.IsSet ? AssetRules.NormalizeCode(request.AssetCode.Value) : asset.AssetCode;

				// The rules apply to a new or changed value; an unchanged one may stay as it is (a device that was archived since, an inactive branch, a driver who left).
				if (newDevice != null && newDevice != asset.GpsDeviceId && !await DeviceUsableAsync(reach, newDevice.Value, cancellationToken)) { outcome = AssetOutcome.GpsDeviceNotFound; return false; }
				if (!reach.IsAll && newUnit != asset.OrgUnitId && !reach.SeesUnit(newUnit)) { outcome = AssetOutcome.OrgUnitNotFound; message = newUnit == null ? OutsideUnit : null; return false; }
				if (newUnit != null && newUnit != asset.OrgUnitId && BranchOutcome(await mOrgAssets.CheckBranchAsync(companyId, newUnit.Value, true, cancellationToken)) is { } branchProblem) { outcome = branchProblem; return false; }
				if (newDriver != null && newDriver != asset.DriverUserId && !(await IsActiveMemberAsync(companyId, newDriver.Value, cancellationToken) && await mAccess.SeesPersonAsync(reach, newDriver.Value, cancellationToken))) { outcome = AssetOutcome.UserNotMember; return false; }
				if (request.FleetGroupId.IsSet && request.FleetGroupId.Value is { } groupId && !await GroupExistsAsync(reach, groupId, cancellationToken)) { outcome = AssetOutcome.FleetGroupNotFound; return false; }
				// 400: a warranty id that is not one of this asset's rows (loads the stored rows; nothing is changed yet).
				if (request.Warranties.IsSet && request.Warranties.Value is { } wantedWarranties && await mWarranties.CheckAsync(asset, wantedWarranties, false, cancellationToken) is { } badIndex) { outcome = AssetOutcome.WarrantyNotFound; badField = $"Warranties[{badIndex}].Id"; return false; }
				// 409s: an asset on loan keeps its branch until the loan is returned (clearing the branch is a change too).
				if (newUnit != asset.OrgUnitId && await mOrgAssets.AssetOnLoanAsync(companyId, assetId, cancellationToken)) { outcome = AssetOutcome.OnLoan; return false; }
				if (newCode != asset.AssetCode && await mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.AssetCode == newCode && a.Id != assetId).AsNoTracking().AnyAsync(cancellationToken)) { outcome = AssetOutcome.CodeTaken; return false; }
				if (newDevice != null && newDevice != asset.GpsDeviceId && await mRepository.GetQueryable<CompanyAsset>(a => a.GpsDeviceId == newDevice && a.Id != assetId).AsNoTracking().AnyAsync(cancellationToken)) { outcome = AssetOutcome.GpsDeviceTaken; return false; }

				asset.AssetCode = newCode;
				if (request.AssetTypeId.IsSet) asset.AssetTypeId = request.AssetTypeId.Value;
				if (request.StatusId.IsSet) asset.StatusId = request.StatusId.Value;
				if (request.OwnershipId.IsSet) asset.OwnershipId = request.OwnershipId.Value;
				asset.OrgUnitId = newUnit;
				asset.GpsDeviceId = newDevice;
				asset.DriverUserId = newDriver;
				AssetFieldMap.ApplyPatch(asset, request);
				if (request.Accessories.IsSet) ReplaceAccessories(asset, AssetRules.CleanNames(request.Accessories.Value));
				if (request.Warranties.IsSet && request.Warranties.Value is { } applied) mWarranties.Apply(asset, applied);
				await mRepository.SaveAsync(cancellationToken);
				if (request.FleetGroupId.IsSet)
				{
					var moved = request.FleetGroupId.Value is { } group ? await mGroups.AssignAsync(companyId, userId, group, assetId, cancellationToken) : await mGroups.UnassignAsync(companyId, userId, assetId, cancellationToken);
					if (moved != FleetGroupOutcome.Done) { outcome = AssetOutcome.FleetGroupNotFound; return false; }
				}
				return true;
			}, cancellationToken);
			if (result != null) return AssetResult<AssetDto>.Fail(result.Value);
			if (outcome != AssetOutcome.Done) return AssetResult<AssetDto>.Fail(outcome, message, badField);
			var dto = await GetAsync(companyId, userId, assetId, cancellationToken);
			return dto == null ? AssetResult<AssetDto>.Fail(AssetOutcome.NotFound) : AssetResult<AssetDto>.Ok(dto);
		}

		/// <summary>The row of a new asset from the request, without its accessories and warranties. Shared by the add and the import.</summary>
		private static CompanyAsset NewAsset(int companyId, AssetCreateDto request)
		{
			var asset = new CompanyAsset
			{
				CompanyId = companyId, AssetCode = AssetRules.NormalizeCode(request.AssetCode), AssetTypeId = request.AssetTypeId, StatusId = request.StatusId, OwnershipId = request.OwnershipId,
				OrgUnitId = request.OrgUnitId, GpsDeviceId = request.GpsDeviceId, DriverUserId = request.DriverUserId, CreationDate = DateTime.UtcNow,
			};
			AssetFieldMap.ApplyCreate(asset, request);
			return asset;
		}

		private Task<bool> GroupExistsAsync(OrgReach reach, int groupId, CancellationToken cancellationToken) =>
			mAccess.Groups(reach, mRepository.GetQueryable<FleetGroup>(g => g.Id == groupId && g.CompanyId == reach.CompanyId)).AsNoTracking().AnyAsync(cancellationToken);

		/// <summary>An existing row whose name matches (case-insensitively) is kept as it is, so a case-only change is a no-op; the others are removed or added.</summary>
		private void ReplaceAccessories(CompanyAsset asset, List<string> wanted)
		{
			foreach (var row in asset.Accessories.ToList())
			{
				if (!wanted.Any(w => string.Equals(w, row.Name, StringComparison.OrdinalIgnoreCase)))
				{
					asset.Accessories.Remove(row);
					mRepository.Delete(row);
				}
			}
			foreach (var name in wanted)
			{
				if (!asset.Accessories.Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))) asset.Accessories.Add(new CompanyAssetAccessory { Name = name });
			}
		}

		/// <summary>
		/// Runs one write. With <paramref name="underOrgLock"/> (the branch is set or changed) it runs in the org write lock's transaction, otherwise it is one row and one SaveAsync. Returns null when the work
		/// ran (its own outcome is then in the caller's variable), or the outcome a concurrency problem or a violated constraint stands for.
		/// </summary>
		private async Task<AssetOutcome?> WriteAsync(int companyId, bool underOrgLock, Func<Task<bool>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			try
			{
				if (underOrgLock) await mOrgAssets.RunUnderOrgLockAsync(companyId, work, cancellationToken);
				else await work();
				return null;
			}
			catch (DbUpdateConcurrencyException)
			{
				db.ChangeTracker.Clear();
				return AssetOutcome.Changed;
			}
			catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && AssetRules.MapConstraint(pg) is { } mapped)
			{
				db.ChangeTracker.Clear();
				return mapped;
			}
		}

		private static AssetOutcome? BranchOutcome(BranchCheck check) => check switch
		{
			BranchCheck.Ok => null,
			BranchCheck.NotFound => AssetOutcome.OrgUnitNotFound,
			BranchCheck.NotBranch => AssetOutcome.OrgUnitNotBranch,
			BranchCheck.Inactive => AssetOutcome.OrgUnitInactive,
			_ => throw new InvalidOperationException($"Unhandled branch check {check}"),
		};

		/// <summary>A device of the company in the set the fleet list shows (Active, MobileLogOutInactive), so the picker never offers one the server refuses; for a limited person only one a vehicle of their level holds.</summary>
		private Task<bool> DeviceUsableAsync(OrgReach reach, int deviceId, CancellationToken cancellationToken)
		{
			var devices = mRepository.GetQueryable<GpsDevice>(d => d.Id == deviceId && d.CompanyId == reach.CompanyId && (d.StatusId == GpsDeviceStatus.Active || d.StatusId == GpsDeviceStatus.MobileLogOutInactive));
			if (!reach.IsAll)
			{
				var seen = mAccess.DeviceIds(reach);
				devices = devices.Where(d => seen.Contains(d.Id));
			}
			return devices.AsNoTracking().AnyAsync(cancellationToken);
		}

		/// <summary>The step 6 member rule (OrgAssignmentsService.Members): User2Company of this company Active or WithOtherCompany, and the user Active. Written out because it must run in SQL.</summary>
		private Task<bool> IsActiveMemberAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			(from m in mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == userId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
			 join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on m.UserId equals u.Id
			 select m.UserId).AnyAsync(cancellationToken);

		private static string DeviceName(string? name, string serial) => string.IsNullOrWhiteSpace(name) ? serial : name;
	}
}
