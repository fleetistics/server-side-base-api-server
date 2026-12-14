using db_model.OrgStructure;

namespace api_server.OrgStructure
{
	/// <summary>
	/// The rules of the tree over the units of one company held in memory (no database, no company filter: the caller passes only that company's units).
	/// A smaller level id is a higher level. Used by <see cref="OrgUnitsService"/> after it holds the company's lock.
	/// </summary>
	public static class OrgTreeRules
	{
		/// <summary>The ids of every unit below <paramref name="unitId"/> (children, their children, ...). Does not contain <paramref name="unitId"/> itself.</summary>
		public static HashSet<int> Descendants(IEnumerable<OrgUnit> units, int unitId)
		{
			var byParent = units.Where(u => u.ParentId != null).ToLookup(u => u.ParentId!.Value, u => u.Id);
			var result = new HashSet<int>();
			var queue = new Queue<int>();
			queue.Enqueue(unitId);
			while (queue.Count > 0)
			{
				foreach (var child in byParent[queue.Dequeue()])
				{
					if (result.Add(child)) queue.Enqueue(child);
				}
			}
			return result;
		}

		/// <summary>
		/// Checks the parent of a unit that will have level <paramref name="levelId"/>: null when fine, else the reason. <paramref name="selfId"/> is the unit being
		/// edited (null on create). <paramref name="parentIsNew"/> is true on create and when the parent changes: only a new parent must be active.
		/// Order: ParentRequired, ParentNotFound, ParentIsDescendant, ParentLevelTooLow, ParentInactive.
		/// </summary>
		public static OrgOutcome? CheckParent(IReadOnlyCollection<OrgUnit> units, int? selfId, short levelId, int? parentId, bool parentIsNew)
		{
			if (parentId == null) return OrgOutcome.ParentRequired;
			var parent = units.FirstOrDefault(u => u.Id == parentId);
			if (parent == null) return OrgOutcome.ParentNotFound;
			// Checked before the level: a descendant always sits lower than the unit, so the level rule would otherwise hide the real reason.
			if (selfId != null && (parent.Id == selfId || Descendants(units, selfId.Value).Contains(parent.Id))) return OrgOutcome.ParentIsDescendant;
			if (parent.OrgUnitLevelId >= levelId) return OrgOutcome.ParentLevelTooLow;
			if (parentIsNew && !parent.IsActive) return OrgOutcome.ParentInactive;
			return null;
		}

		/// <summary>ChildLevelTooHigh when a child of <paramref name="selfId"/> has a level at or above <paramref name="levelId"/>.</summary>
		public static OrgOutcome? CheckChildren(IEnumerable<OrgUnit> units, int selfId, short levelId) =>
			units.Any(u => u.ParentId == selfId && u.OrgUnitLevelId <= levelId) ? OrgOutcome.ChildLevelTooHigh : null;
	}
}
