using System.ComponentModel.DataAnnotations;
using System.Globalization;
using api_server.OrgAssets;
using db_model.Assets;
using db_model.Companies;
using db_model.FleetManagement;
using db_model.OrgStructure;
using db_model.UserManagement;
using Microsoft.EntityFrameworkCore;

namespace api_server.Assets
{
	public sealed partial class AssetsService
	{
		public async Task<AssetResult<AssetImportResultDto>> ImportAsync(int companyId, int userId, AssetImportDto request, CancellationToken cancellationToken)
		{
			var rows = request.Rows!.Select(r => r!).ToList();
			static string? T(string? value) => AssetRules.Text(value);

			var reach = await mAccess.ReachAsync(companyId, userId, cancellationToken);
			// Looked up once for the file, not per row. Units and people outside the caller's level are unknown to the file.
			var types = (await mRepository.GetQueryable<AssetType>().AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync(cancellationToken)).ToDictionary(x => x.Name, x => x.Id, StringComparer.OrdinalIgnoreCase);
			var statuses = (await mRepository.GetQueryable<AssetStatus>().AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync(cancellationToken)).ToDictionary(x => x.Name, x => x.Id, StringComparer.OrdinalIgnoreCase);
			var ownerships = (await mRepository.GetQueryable<AssetOwnership>().AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync(cancellationToken)).ToDictionary(x => x.Name, x => x.Id, StringComparer.OrdinalIgnoreCase);
			var branches = (await mAccess.OnUnits(reach, mRepository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId && (u.OrgUnitLevelId == OrgUnitLevel.Branch || u.OrgUnitLevelId == OrgUnitLevel.Department)), u => (int?)u.Id).AsNoTracking().Select(u => new { u.Id, u.Name }).ToListAsync(cancellationToken))
				.ToLookup(u => u.Name.Trim(), u => u.Id, StringComparer.OrdinalIgnoreCase);
			var groups = (await mAccess.Groups(reach, mRepository.GetQueryable<FleetGroup>(g => g.CompanyId == companyId)).AsNoTracking().Select(g => new { g.Id, g.Name }).ToListAsync(cancellationToken))
				.ToLookup(g => g.Name.Trim(), g => g.Id, StringComparer.OrdinalIgnoreCase);
			var members = rows.Any(r => T(r.Operator) != null)
				? await (from m in mAccess.People(reach, mRepository.GetQueryable<User2Company>(m => m.CompanyId == companyId && (m.StatusId == User2CompanyStatus.Active || m.StatusId == User2CompanyStatus.WithOtherCompany)), m => (int?)m.UserId).AsNoTracking()
						 join u in mRepository.GetQueryable<User>(u => u.StatusId == UserStatus.Active).AsNoTracking() on m.UserId equals u.Id
						 select new { u.Id, u.DisplayName, u.Email }).ToListAsync(cancellationToken)
				: [];
			var byName = members.ToLookup(m => m.DisplayName.Trim(), m => m.Id, StringComparer.OrdinalIgnoreCase);
			var byEmail = members.Where(m => m.Email != null).ToLookup(m => m.Email!.Trim(), m => m.Id, StringComparer.OrdinalIgnoreCase);
			var codes = rows.Select(r => T(r.AssetCode)).OfType<string>().Distinct().ToList();

			var skipped = new List<AssetImportSkipDto>();
			var good = new List<(AssetImportRowDto Row, AssetCreateDto Asset)>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var row in rows)
			{
				void Skip(string reason) => skipped.Add(new AssetImportSkipDto { Line = row.Line, Reason = reason });
				var code = T(row.AssetCode);
				if (code == null) { Skip("Asset ID is empty."); continue; }
				if (!seen.Add(code)) { Skip($"Asset ID \"{code}\" is in the file twice."); continue; }
				if (T(row.Type) is not { } typeName) { Skip("Type is empty."); continue; }
				if (!types.TryGetValue(typeName, out var type)) { Skip($"Unknown type \"{typeName}\"."); continue; }
				var asset = new AssetCreateDto { AssetCode = code, AssetTypeId = type, Make = T(row.Make), Model = T(row.Model), Vin = T(row.Vin) };
				if (T(row.Status) is { } statusName)
				{
					if (!statuses.TryGetValue(statusName, out var status)) { Skip($"Unknown status \"{statusName}\"."); continue; }
					asset.StatusId = status;
				}
				if (T(row.Ownership) is { } ownershipName)
				{
					if (!ownerships.TryGetValue(ownershipName, out var ownership)) { Skip($"Unknown ownership \"{ownershipName}\"."); continue; }
					asset.OwnershipId = ownership;
				}
				if (T(row.Year) is { } yearText)
				{
					if (!short.TryParse(yearText, NumberStyles.None, CultureInfo.InvariantCulture, out var year)) { Skip($"Year \"{yearText}\" is not a year."); continue; }
					asset.Year = year;
				}
				if (T(row.Branch) is { } branchName)
				{
					var found = branches[branchName].ToList();
					if (found.Count != 1) { Skip(found.Count == 0 ? $"There is no branch \"{branchName}\"." : $"More than one branch is \"{branchName}\"."); continue; }
					asset.OrgUnitId = found[0];
				}
				if (T(row.Group) is { } groupName)
				{
					var found = groups[groupName].ToList();
					if (found.Count != 1) { Skip(found.Count == 0 ? $"There is no group \"{groupName}\"." : $"More than one group is \"{groupName}\"."); continue; }
					asset.FleetGroupId = found[0];
				}
				if (T(row.Operator) is { } who)
				{
					var found = byName[who].Concat(byEmail[who]).Distinct().ToList();
					if (found.Count != 1) { Skip(found.Count == 0 ? $"No active member is \"{who}\"." : $"More than one member is \"{who}\"."); continue; }
					asset.DriverUserId = found[0];
				}
				if (!reach.IsAll && asset.OrgUnitId == null) { Skip("Give a branch or department of your level."); continue; }
				// The checks of adding one asset.
				var problems = new List<ValidationResult>();
				if (!Validator.TryValidateObject(asset, new ValidationContext(asset), problems, validateAllProperties: true)) { Skip(problems[0].ErrorMessage ?? "The row is not valid."); continue; }
				good.Add((row, asset));
			}

			var added = 0;
			var taken = new List<AssetImportSkipDto>();
			var locked = good.Any(g => g.Asset.OrgUnitId != null || g.Asset.FleetGroupId != null);
			var result = await WriteAsync(companyId, locked, async () =>
			{
				// The block may run again, so everything it decides starts over.
				added = 0;
				taken.Clear();
				var used = (await mRepository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && codes.Contains(a.AssetCode)).AsNoTracking().Select(a => a.AssetCode).ToListAsync(cancellationToken))
					.ToHashSet(StringComparer.OrdinalIgnoreCase);
				var branchProblems = new Dictionary<int, bool>();
				var saved = new List<(CompanyAsset Row, int? Group)>();
				foreach (var (row, asset) in good)
				{
					if (used.Contains(asset.AssetCode)) { taken.Add(new AssetImportSkipDto { Line = row.Line, Reason = $"Asset ID \"{asset.AssetCode}\" is already used." }); continue; }
					if (asset.OrgUnitId is { } unit)
					{
						if (!branchProblems.TryGetValue(unit, out var usable)) branchProblems[unit] = usable = await mOrgAssets.CheckBranchAsync(companyId, unit, true, cancellationToken) == BranchCheck.Ok;
						if (!usable) { taken.Add(new AssetImportSkipDto { Line = row.Line, Reason = "That branch is inactive." }); continue; }
					}
					var entity = NewAsset(companyId, asset);
					mRepository.Create(entity);
					saved.Add((entity, asset.FleetGroupId));
				}
				await mRepository.SaveAsync(cancellationToken);
				foreach (var (entity, group) in saved)
					if (group is { } id) mRepository.Create(new FleetGroup2CompanyAsset { CompanyAssetId = entity.Id, FleetGroupId = id });
				await mRepository.SaveAsync(cancellationToken);
				added = saved.Count;
				return true;
			}, cancellationToken);
			// Another user took a code between the read and the write: the transaction saved nothing.
			if (result != null) return AssetResult<AssetImportResultDto>.Fail(AssetOutcome.Changed, "The assets changed while the file was being imported. Nothing was saved; try again.");
			return AssetResult<AssetImportResultDto>.Ok(new AssetImportResultDto { Added = added, Skipped = skipped.Concat(taken).OrderBy(s => s.Line).ToList() });
		}
	}
}
