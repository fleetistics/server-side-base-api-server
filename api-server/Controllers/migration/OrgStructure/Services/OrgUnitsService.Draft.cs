using api_server.FleetManagement;
using api_server.OrgAccess;
using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	public sealed partial class OrgUnitsService
	{
		public Task<OrgResult<OrgUnitDto>> SaveDraftAsync(int companyId, int userId, OrgUnitDraftDto request, CancellationToken cancellationToken) =>
			WriteAsync(companyId, userId, (units, reach) => ApplyDraftAsync(companyId, units, reach, request, cancellationToken), cancellationToken);

		/// <summary>Checks the tree as it will be after all changes, then writes it in an order the constraints allow.</summary>
		private async Task<OrgResult<OrgUnitDto>> ApplyDraftAsync(int companyId, List<OrgUnit> units, OrgReach reach, OrgUnitDraftDto request, CancellationToken cancellationToken)
		{
			var stored = units.ToDictionary(u => u.Id);
			// The tree as it will be: copies, so nothing tracked changes before every check has passed. An added level has a negative id until it is saved.
			var after = units.Select(Copy).ToDictionary(u => u.Id);
			var labels = units.ToDictionary(u => u.Id, u => u.Id.ToString());
			OrgResult<OrgUnitDto> Refuse(OrgOutcome outcome, int id, string? message = null) =>
				new(outcome, null, message, labels.GetValueOrDefault(id), after.TryGetValue(id, out var u) ? u.Name : stored.GetValueOrDefault(id)?.Name);

			const string Gone = "It was removed meanwhile. Reload the tree.";
			const string Moved = "Someone else changed it meanwhile. Reload the tree.";
			// A level outside the caller's own answers like one that is not there.
			var named = request.Removed.Select(r => r.Id).Concat(request.Changed.Select(c => c.Id))
				.Concat(request.Added.Where(a => a.ParentKey == null && a.ParentId != null).Select(a => a.ParentId!.Value))
				.Concat(request.Changed.Where(c => c.ParentKey == null && c.ParentId is { IsSet: true } && c.ParentId.Value != null && c.ParentId.Value != stored.GetValueOrDefault(c.Id)?.ParentId).Select(c => c.ParentId.Value!.Value));
			foreach (var id in named)
				if (!reach.SeesUnit(id)) return new(OrgOutcome.Changed, null, Gone, id.ToString());
			var removed = new List<OrgUnit>();
			foreach (var r in request.Removed)
			{
				if (!stored.TryGetValue(r.Id, out var unit)) return new(OrgOutcome.Changed, null, Gone, r.Id.ToString());
				if (WorkOrderRules.Version(unit.LatestUpdate) != r.Version) return Refuse(OrgOutcome.Changed, r.Id, Moved);
				if (unit.ParentId == null) return Refuse(OrgOutcome.RootLocked, r.Id);
				removed.Add(unit);
				after.Remove(r.Id);
			}

			var keys = new Dictionary<string, int>(StringComparer.Ordinal);
			var nextId = -1;
			foreach (var a in request.Added)
			{
				keys[a.Key] = nextId;
				labels[nextId] = a.Key;
				after[nextId] = new OrgUnit
				{
					Id = nextId, CompanyId = companyId, OrgUnitLevelId = a.LevelId, Name = OrgUnitText.NormalizeName(a.Name)!, Code = OrgUnitText.NormalizeCode(a.Code),
					Location = OrgUnitText.NormalizeLocation(a.Location), IsActive = true,
					Street = OrgUnitText.NormalizeLocation(a.Street), City = OrgUnitText.NormalizeLocation(a.City), State = OrgUnitText.NormalizeState(a.State), Zip = OrgUnitText.NormalizeLocation(a.Zip),
				};
				OrgUnitText.DeriveLocation(after[nextId], false);
				nextId--;
			}
			// A parent given by a key that no added level has does not exist.
			int? ParentOf(string? key, int? id) => key == null ? id : keys.TryGetValue(key, out var found) ? found : int.MinValue;
			foreach (var a in request.Added) after[keys[a.Key]].ParentId = ParentOf(a.ParentKey, a.ParentId);

			foreach (var c in request.Changed)
			{
				if (!stored.TryGetValue(c.Id, out var unit) || !after.TryGetValue(c.Id, out var next)) return new(OrgOutcome.Changed, null, Gone, c.Id.ToString());
				if (WorkOrderRules.Version(unit.LatestUpdate) != c.Version) return Refuse(OrgOutcome.Changed, c.Id, Moved);
				if (c.LevelId.IsSet) next.OrgUnitLevelId = c.LevelId.Value;
				if (c.ParentKey != null || c.ParentId.IsSet) next.ParentId = ParentOf(c.ParentKey, c.ParentId.IsSet ? c.ParentId.Value : null);
				if (c.Name.IsSet) next.Name = OrgUnitText.NormalizeName(c.Name.Value)!;
				if (c.Code.IsSet) next.Code = OrgUnitText.NormalizeCode(c.Code.Value);
				if (c.Location.IsSet) next.Location = OrgUnitText.NormalizeLocation(c.Location.Value);
				var hadCity = next.City != null;
				if (c.Street.IsSet) next.Street = OrgUnitText.NormalizeLocation(c.Street.Value);
				if (c.City.IsSet) next.City = OrgUnitText.NormalizeLocation(c.City.Value);
				if (c.State.IsSet) next.State = OrgUnitText.NormalizeState(c.State.Value);
				if (c.Zip.IsSet) next.Zip = OrgUnitText.NormalizeLocation(c.Zip.Value);
				OrgUnitText.DeriveLocation(next, hadCity);
				if (c.IsActive.IsSet) next.IsActive = c.IsActive.Value;
				if (unit.ParentId == null && (next.OrgUnitLevelId != unit.OrgUnitLevelId || next.ParentId != null || next.IsActive != unit.IsActive)) return Refuse(OrgOutcome.RootLocked, c.Id);
			}

			var tree = after.Values.ToList();
			// A level under a removed one does not move up by itself.
			foreach (var unit in removed)
				if (tree.Any(u => u.ParentId == unit.Id)) return Refuse(OrgOutcome.HasChildren, unit.Id);
			foreach (var next in tree)
			{
				var was = stored.GetValueOrDefault(next.Id);
				var levelChanged = was != null && next.OrgUnitLevelId != was.OrgUnitLevelId;
				var parentChanged = was == null || next.ParentId != was.ParentId;
				if ((was == null || was.ParentId != null) && (levelChanged || parentChanged)
					&& OrgTreeRules.CheckParent(tree, was == null ? null : next.Id, next.OrgUnitLevelId, next.ParentId, parentChanged) is { } parentProblem) return Refuse(parentProblem, next.Id);
				if (levelChanged && OrgTreeRules.CheckChildren(tree, next.Id, next.OrgUnitLevelId) is { } childProblem) return Refuse(childProblem, next.Id);
				if (was != null && await LevelProblemAsync(companyId, was, next.OrgUnitLevelId, cancellationToken) is { } levelProblem) return Refuse(levelProblem, next.Id);
				// Names are compared without case, as the column's collation does.
				if ((was == null || parentChanged || next.Name != was.Name) && next.ParentId != null
					&& tree.Any(o => o.Id != next.Id && o.ParentId == next.ParentId && string.Equals(o.Name, next.Name, StringComparison.OrdinalIgnoreCase))) return Refuse(OrgOutcome.NameTaken, next.Id);
				if (next.Code != null && next.Code != was?.Code && tree.Any(o => o.Id != next.Id && o.Code == next.Code)) return Refuse(OrgOutcome.CodeTaken, next.Id);
			}
			foreach (var unit in removed)
				if (await InUseAsync(companyId, unit.Id, cancellationToken) is { } inUse) return Refuse(inUse, unit.Id);

			// Everything is checked. First free the names and codes that change hands, so that no unique index breaks halfway (two levels may exchange theirs).
			var changed = request.Changed.Select(c => c.Id).Where(id => after.ContainsKey(id)).ToList();
			foreach (var id in changed)
			{
				var unit = stored[id];
				var next = after[id];
				if (unit.ParentId != null && (next.Name != unit.Name || next.ParentId != unit.ParentId)) unit.Name = Parked(id);
				if (next.Code != unit.Code) unit.Code = null;
			}
			foreach (var unit in removed)
			{
				unit.Name = Parked(unit.Id);
				unit.Code = null;
			}
			await mRepository.SaveAsync(cancellationToken);

			// New levels from the top down, so that a parent has its id before its children.
			var savedIds = new Dictionary<int, int>();
			int? Real(int? id) => id < 0 ? savedIds[id.Value] : id;
			foreach (var level in after.Values.Where(u => u.Id < 0).GroupBy(u => u.OrgUnitLevelId).OrderBy(g => g.Key))
			{
				var created = level.Select(u => (Temp: u.Id, Unit: new OrgUnit
				{
					CompanyId = companyId, ParentId = Real(u.ParentId), OrgUnitLevelId = u.OrgUnitLevelId, Name = u.Name, Code = u.Code, Location = u.Location, IsActive = true,
					Street = u.Street, City = u.City, State = u.State, Zip = u.Zip,
				})).ToList();
				foreach (var (_, unit) in created) mRepository.Create(unit);
				await mRepository.SaveAsync(cancellationToken);
				foreach (var (temp, unit) in created) savedIds[temp] = unit.Id;
			}
			// Moves and edits.
			foreach (var id in changed)
			{
				var unit = stored[id];
				var next = after[id];
				unit.OrgUnitLevelId = next.OrgUnitLevelId;
				unit.ParentId = Real(next.ParentId);
				unit.Name = next.Name;
				unit.Code = next.Code;
				unit.Location = next.Location;
				unit.Street = next.Street;
				unit.City = next.City;
				unit.State = next.State;
				unit.Zip = next.Zip;
				unit.IsActive = next.IsActive;
			}
			await mRepository.SaveAsync(cancellationToken);
			// Removals from the bottom up.
			foreach (var level in removed.GroupBy(u => u.OrgUnitLevelId).OrderByDescending(g => g.Key))
			{
				foreach (var unit in level) mRepository.Delete(unit);
				await mRepository.SaveAsync(cancellationToken);
			}
			return new(OrgOutcome.Done);
		}

		/// <summary>A name no level can have asked for, held only inside the transaction.</summary>
		private static string Parked(int id) => $"\u0001{id}";

		private static OrgUnit Copy(OrgUnit u) => new()
		{
			Id = u.Id, CompanyId = u.CompanyId, ParentId = u.ParentId, OrgUnitLevelId = u.OrgUnitLevelId, Name = u.Name, Code = u.Code, Location = u.Location, IsActive = u.IsActive,
			Street = u.Street, City = u.City, State = u.State, Zip = u.Zip,
		};
	}
}
