using System.Text.RegularExpressions;
using api_server.CompanySettings;
using api_server.Controllers.Menu.Services;
using api_server.FleetManagement;
using api_server.Jobs;
using api_server.RoleGuards;
using db_model.Assets;
using db_model.Companies;
using db_model.Rideshare;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Rideshare
{
	public sealed record RideshareKeyResult<T>(T? Value = default, int Status = StatusCodes.Status200OK, string? Code = null, string? Detail = null,
		Dictionary<string, string[]>? Errors = null);

	/// <summary>
	/// Key boxes and breakdown help. Both are changed by supervisors and higher only (<see cref="CanManageAsync"/>), which every read of the boxes, of a code
	/// and every change asks again. Box codes are secrets: they are answered by <see cref="CodeAsync"/> alone and are never logged or put into a message.
	/// </summary>
	public interface IRideshareKeyBoxService
	{
		/// <summary>An active member whose role is the system role Administrator or Fleet Manager, or has Edit on Rideshare in the company's menu.</summary>
		Task<bool> CanManageAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RideshareKeyResult<RideshareKeyBoxListDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RideshareKeyResult<RideshareKeyBoxCodeDto>> CodeAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		/// <summary>A new box when <paramref name="id"/> is null.</summary>
		Task<RideshareKeyResult<bool>> SaveAsync(int companyId, int userId, int? id, RideshareKeyBoxSaveDto request, CancellationToken cancellationToken);
		Task<RideshareKeyResult<bool>> RemoveAsync(int companyId, int userId, int id, string? version, CancellationToken cancellationToken);
		Task<RideshareBreakdownDto> BreakdownAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<RideshareKeyResult<bool>> SaveBreakdownAsync(int companyId, int userId, RideshareBreakdownSaveDto request, CancellationToken cancellationToken);
	}

	public sealed class RideshareKeyBoxService(IRepository repository, ICompanySettingsService settings, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IRideshareKeyBoxService
	{
		private const string PagePath = "rideshare/index";
		private static readonly string[] ManagerRoles = ["Administrator", "Fleet Manager"];
		private static readonly Regex CodePattern = new($"^[0-9A-Za-z*#-]{{{RideshareKeyLimits.CodeMin},{RideshareKeyLimits.Code}}}$");

		public async Task<bool> CanManageAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var roleId = await repository.GetQueryable<User2Company>(m => m.CompanyId == companyId && m.UserId == userId
					&& (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)).AsNoTracking()
				.Select(m => (int?)m.PermissionRoleId).FirstOrDefaultAsync(cancellationToken);
			if (roleId == null) return false;
			// A company's own role of the same name does not count.
			var systemRoles = await repository.GetQueryable<PermissionRole>(r => r.CompanyId == null).AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync(cancellationToken);
			if (systemRoles.Any(r => r.Id == roleId && ManagerRoles.Contains(r.Name?.Trim(), StringComparer.OrdinalIgnoreCase))) return true;
			var scope = await MenuScope.LoadAsync(repository, companyId, cancellationToken);
			if (scope == null) return false;
			var rights = await RightsLimit.OfUserAsync(repository, scope, companyId, userId, cancellationToken);
			return scope.Pages.Values.Where(p => string.Equals(p.Path.Trim('/'), PagePath, StringComparison.OrdinalIgnoreCase))
				.Any(p => rights.GetValueOrDefault(new RightsLimit.Target(true, p.Id)).HasFlag(RightsLimit.Rights.Edit));
		}

		public async Task<RideshareKeyResult<RideshareKeyBoxListDto>> ListAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<RideshareKeyBoxListDto>();
			var now = time.GetUtcNow().UtcDateTime;
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var boxes = await Seen(reach).AsNoTracking().OrderBy(b => b.SerialKey)
				.Select(b => new { b.Id, b.Serial, b.CompanyAssetId, b.LatestUpdate }).ToListAsync(cancellationToken);
			var assetIds = boxes.Where(b => b.CompanyAssetId != null).Select(b => b.CompanyAssetId!.Value).ToList();
			var assets = await RideshareCommon.Assets(repository, companyId).Where(a => assetIds.Contains(a.Id)).Select(a => new { a.Id, a.AssetCode, a.Year, a.Make, a.Model })
				.ToDictionaryAsync(a => a.Id, cancellationToken);
			var open = await RideshareCommon.Reservations(repository, companyId)
				.Where(r => assetIds.Contains(r.CompanyAssetId) && (r.StatusId == RideshareStatus.CheckedOut || (r.StatusId == RideshareStatus.Reserved && r.EndDate > now)))
				.OrderBy(r => r.StartDate).Select(r => new { r.CompanyAssetId, r.Number }).ToListAsync(cancellationToken);
			var moves = (await repository.GetQueryable<RideshareKeyBoxMove>(m => m.CompanyId == companyId).AsNoTracking()
					.GroupBy(m => m.KeyBoxId).Select(g => g.OrderByDescending(m => m.Id).First()).ToListAsync(cancellationToken))
				.ToDictionary(m => m.KeyBoxId);
			var names = await JobContacts.NamesAsync(repository, moves.Values.Select(m => m.ByUserId), cancellationToken);
			return new(new RideshareKeyBoxListDto
			{
				TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
				Items = boxes.Select(b =>
				{
					var asset = b.CompanyAssetId is { } assetId ? assets.GetValueOrDefault(assetId) : null;
					var move = moves.GetValueOrDefault(b.Id);
					return new RideshareKeyBoxDto
					{
						Id = b.Id, Serial = b.Serial, CompanyAssetId = b.CompanyAssetId, AssetCode = asset?.AssetCode,
						AssetName = asset == null ? null : RideshareCommon.AssetName(asset.Year, asset.Make, asset.Model), Version = WorkOrderRules.Version(b.LatestUpdate),
						MovedBy = move == null ? null : names.GetValueOrDefault(move.ByUserId), MovedDate = move?.Date,
						OpenReservations = open.Where(r => r.CompanyAssetId == b.CompanyAssetId).Select(r => RideshareCommon.Number(r.Number)).ToList(),
					};
				}).ToList(),
			});
		}

		public async Task<RideshareKeyResult<RideshareKeyBoxCodeDto>> CodeAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<RideshareKeyBoxCodeDto>();
			var code = await Seen(await access.ReachAsync(companyId, userId, cancellationToken)).AsNoTracking().Where(b => b.Id == id).Select(b => b.Code).SingleOrDefaultAsync(cancellationToken);
			return code == null ? NotFound<RideshareKeyBoxCodeDto>() : new(new RideshareKeyBoxCodeDto { Code = code });
		}

		public async Task<RideshareKeyResult<bool>> SaveAsync(int companyId, int userId, int? id, RideshareKeyBoxSaveDto request, CancellationToken cancellationToken)
		{
			if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<bool>();
			var serial = (request.Serial ?? "").Trim();
			var code = (request.Code ?? "").Trim();
			var errors = new Dictionary<string, string[]>();
			if (serial.Length == 0) errors["Serial"] = ["Enter the serial number."];
			else if (serial.Length > RideshareKeyLimits.Serial) errors["Serial"] = [$"The serial number can have at most {RideshareKeyLimits.Serial} characters."];
			if ((code.Length > 0 || id == null) && !CodePattern.IsMatch(code)) errors["Code"] = ["The code has 3 to 12 letters, digits, *, # or -."];
			if (errors.Count > 0) return Invalid(errors);

			return await OnCompanyLockAsync<bool>(companyId, async () =>
			{
				if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<bool>();
				var reach = await access.ReachAsync(companyId, userId, cancellationToken);
				var target = request.CompanyAssetId;
				// A box without a vehicle has no place in the organization: a limited person could not see it any more.
				if (!reach.IsAll && target == null) return Invalid(new Dictionary<string, string[]> { ["CompanyAssetId"] = ["Choose a vehicle of your level."] });
				RideshareKeyBox? box = null;
				if (id != null)
				{
					box = await Seen(reach).AsTracking().SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
					if (box == null) return NotFound<bool>();
					if (WorkOrderRules.Version(box.LatestUpdate) != request.Version) return Changed<bool>("Someone else changed this key box.");
				}
				// A box does not newly go onto a sold asset; one that is already there can still be edited.
				var stays = box != null && box.CompanyAssetId == target;
				if (target != null && !await access.Vehicles(reach, RideshareCommon.Assets(repository, companyId)).AnyAsync(a => a.Id == target && (stays || a.StatusId != AssetStatus.Sold), cancellationToken))
					return new(Status: StatusCodes.Status404NotFound, Code: "AssetNotFound", Detail: "There is no such asset.");
				var key = serial.ToUpperInvariant();
				if (await Boxes(companyId).AnyAsync(b => b.SerialKey == key && b.Id != (id ?? 0), cancellationToken))
					return new(Status: StatusCodes.Status409Conflict, Code: "SerialTaken", Detail: "A key box with this serial number exists already.");

				var now = time.GetUtcNow().UtcDateTime;
				// The box already on the asset comes off first: an asset has one box.
				if (target != null)
				{
					var there = await Boxes(companyId).AsTracking().SingleOrDefaultAsync(b => b.CompanyAssetId == target && b.Id != (id ?? 0), cancellationToken);
					if (there != null)
					{
						there.CompanyAssetId = null;
						AddMove(companyId, there.Id, target, null, userId, now);
						await repository.SaveAsync(cancellationToken);
					}
				}
				var from = box?.CompanyAssetId;
				if (box == null)
				{
					box = new RideshareKeyBox { CompanyId = companyId, Serial = serial, SerialKey = key, Code = code, CompanyAssetId = target };
					repository.Create(box);
				}
				else
				{
					box.Serial = serial;
					box.SerialKey = key;
					if (code.Length > 0) box.Code = code;
					box.CompanyAssetId = target;
				}
				await repository.SaveAsync(cancellationToken);
				if (from != target)
				{
					AddMove(companyId, box.Id, from, target, userId, now);
					await repository.SaveAsync(cancellationToken);
				}
				return new(true);
			}, cancellationToken);
		}

		public async Task<RideshareKeyResult<bool>> RemoveAsync(int companyId, int userId, int id, string? version, CancellationToken cancellationToken)
		{
			if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<bool>();
			return await OnCompanyLockAsync<bool>(companyId, async () =>
			{
				if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<bool>();
				var box = await Seen(await access.ReachAsync(companyId, userId, cancellationToken)).AsTracking().SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
				if (box == null) return NotFound<bool>();
				if (WorkOrderRules.Version(box.LatestUpdate) != version) return Changed<bool>("Someone else changed this key box.");
				var now = time.GetUtcNow().UtcDateTime;
				if (box.CompanyAssetId != null) AddMove(companyId, box.Id, box.CompanyAssetId, null, userId, now);
				box.CompanyAssetId = null;
				box.Code = "";
				box.RemovedDate = now;
				await repository.SaveAsync(cancellationToken);
				return new(true);
			}, cancellationToken);
		}

		public async Task<RideshareBreakdownDto> BreakdownAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var help = await repository.GetQueryable<RideshareBreakdownHelp>(h => h.CompanyId == companyId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
			var names = help == null ? null : await JobContacts.NamesAsync(repository, [help.SavedByUserId], cancellationToken);
			return new RideshareBreakdownDto
			{
				CanManage = await CanManageAsync(companyId, userId, cancellationToken),
				WhatToDo = help?.WhatToDo,
				Contacts = await RideshareCommon.BreakdownContactsAsync(repository, companyId, cancellationToken),
				Version = help == null ? null : WorkOrderRules.Version(help.LatestUpdate),
				SavedBy = help == null ? null : names!.GetValueOrDefault(help.SavedByUserId),
				SavedDate = help?.SavedDate,
				TimeZoneId = await settings.GetTimeZoneIdAsync(companyId, cancellationToken),
			};
		}

		public async Task<RideshareKeyResult<bool>> SaveBreakdownAsync(int companyId, int userId, RideshareBreakdownSaveDto request, CancellationToken cancellationToken)
		{
			if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<bool>();
			var whatToDo = (request.WhatToDo ?? "").Trim();
			var errors = new Dictionary<string, string[]>();
			if (whatToDo.Length == 0) errors["WhatToDo"] = ["Enter what to do."];
			else if (whatToDo.Length > RideshareKeyLimits.WhatToDo) errors["WhatToDo"] = [$"At most {RideshareKeyLimits.WhatToDo} characters."];
			var contacts = request.Contacts ?? [];
			if (contacts.Count is < 1 or > RideshareKeyLimits.Contacts) errors["Contacts"] = [$"Add 1 to {RideshareKeyLimits.Contacts} contacts."];
			var rows = new List<RideshareBreakdownContact>();
			for (var i = 0; i < contacts.Count && i < RideshareKeyLimits.Contacts; i++)
			{
				var name = (contacts[i]?.Name ?? "").Trim();
				var when = (contacts[i]?.WhenToCall ?? "").Trim();
				// Spaces, dashes, dots and brackets are how phone numbers are typed; anything else is refused.
				var phone = Regex.Replace(contacts[i]?.Phone ?? "", @"[\s().-]", "");
				if (name.Length is 0 or > RideshareKeyLimits.ContactName) errors[$"Contacts[{i}].Name"] = [$"Enter a name of at most {RideshareKeyLimits.ContactName} characters."];
				if (when.Length is 0 or > RideshareKeyLimits.ContactWhen) errors[$"Contacts[{i}].WhenToCall"] = [$"Enter when to call, at most {RideshareKeyLimits.ContactWhen} characters."];
				if (phone != "911" && !Regex.IsMatch(phone, "^[0-9]{10}$")) errors[$"Contacts[{i}].Phone"] = ["Enter 10 digits, or 911."];
				else rows.Add(new RideshareBreakdownContact { CompanyId = companyId, Position = (short)(i + 1), Name = name, WhenToCall = when, Phone = phone });
			}
			if (errors.Count > 0) return Invalid(errors);

			return await OnCompanyLockAsync<bool>(companyId, async () =>
			{
				if (!await CanManageAsync(companyId, userId, cancellationToken)) return Forbidden<bool>();
				var help = await repository.GetQueryable<RideshareBreakdownHelp>(h => h.CompanyId == companyId).AsTracking().SingleOrDefaultAsync(cancellationToken);
				if ((help == null ? null : WorkOrderRules.Version(help.LatestUpdate)) != request.Version) return Changed<bool>("Someone else saved the breakdown help.");
				var old = await repository.GetQueryable<RideshareBreakdownContact>(c => c.CompanyId == companyId).AsTracking().ToListAsync(cancellationToken);
				foreach (var contact in old) repository.Delete(contact);
				await repository.SaveAsync(cancellationToken);
				var now = time.GetUtcNow().UtcDateTime;
				if (help == null) repository.Create(new RideshareBreakdownHelp { CompanyId = companyId, WhatToDo = whatToDo, SavedByUserId = userId, SavedDate = now });
				else
				{
					help.WhatToDo = whatToDo;
					help.SavedByUserId = userId;
					help.SavedDate = now;
				}
				foreach (var row in rows) repository.Create(row);
				await repository.SaveAsync(cancellationToken);
				return new(true);
			}, cancellationToken);
		}

		/// <summary>The boxes on the vehicles the caller sees.</summary>
		private IQueryable<RideshareKeyBox> Seen(api_server.OrgAccess.OrgReach reach)
		{
			var boxes = Boxes(reach.CompanyId);
			if (reach.IsAll) return boxes;
			var vehicles = access.VehicleIds(reach);
			return boxes.Where(b => b.CompanyAssetId != null && vehicles.Contains(b.CompanyAssetId.Value));
		}

		private IQueryable<RideshareKeyBox> Boxes(int companyId) => repository.GetQueryable<RideshareKeyBox>(b => b.CompanyId == companyId && b.RemovedDate == null);

		private void AddMove(int companyId, int boxId, int? from, int? to, int userId, DateTime now) =>
			repository.Create(new RideshareKeyBoxMove { CompanyId = companyId, KeyBoxId = boxId, FromAssetId = from, ToAssetId = to, ByUserId = userId, Date = now });

		private async Task<RideshareKeyResult<T>> OnCompanyLockAsync<T>(int companyId, Func<Task<RideshareKeyResult<T>>> work, CancellationToken cancellationToken)
		{
			var db = repository.DbContext;
			return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				await RideshareCommon.CompanyLockAsync(repository, companyId, cancellationToken);
				var result = await work();
				if (result.Code == null) await transaction.CommitAsync(cancellationToken);
				return result;
			});
		}

		private static RideshareKeyResult<T> Forbidden<T>() => new(Status: StatusCodes.Status403Forbidden, Code: "SupervisorRequired",
			Detail: "Key boxes and breakdown help are changed by supervisors and higher.");
		private static RideshareKeyResult<T> NotFound<T>() => new(Status: StatusCodes.Status404NotFound, Code: "KeyBoxNotFound", Detail: "There is no such key box.");
		private static RideshareKeyResult<T> Changed<T>(string detail) => new(Status: StatusCodes.Status409Conflict, Code: "Changed", Detail: detail);
		private static RideshareKeyResult<bool> Invalid(Dictionary<string, string[]> errors) =>
			new(Status: StatusCodes.Status400BadRequest, Code: "ValidationFailed", Detail: "Check the entries.", Errors: errors);
	}
}
