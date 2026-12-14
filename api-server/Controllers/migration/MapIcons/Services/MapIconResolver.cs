namespace api_server.MapIcons
{
	/// <summary>The slot of an assignment row; all the resolver needs. A null company is a platform row, a null kind or state means "any".</summary>
	public sealed record MapIconSlotRow(int Id, int? CompanyId, short CategoryId, short? KindId, short? StateId);

	/// <summary>The row the chain chose and the step (1 to 8) that found it.</summary>
	public sealed record MapIconResolution(MapIconSlotRow Row, int Step);

	/// <summary>
	/// Which assignment a thing gets (companyMapIcons_spec.md section 5). A pure function over a list of rows: it exists once here (admin
	/// preview, tests) and once in the client (drawing), and both must pass <c>tests/MapIconResolution.fixture.json</c>.
	/// Steps: 1 to 4 are the company's own rows (exact, kind only, state only, category only), 5 to 8 the platform's, same order. Every company
	/// row beats every platform row. A step that needs a kind or a state the thing does not have is skipped, and a row only matches a step
	/// when its kind and state are exactly what the step asks for (a row for a kind with no state is "kind only", never "exact").
	/// </summary>
	public static class MapIconResolver
	{
		public static MapIconResolution? Resolve(IEnumerable<MapIconSlotRow> rows, int? companyId, short categoryId, short? kindId, short? stateId)
		{
			var forCategory = rows.Where(r => r.CategoryId == categoryId).ToList();
			var step = 0;
			foreach (var scopeIsCompany in new[] { true, false })
			{
				if (scopeIsCompany && companyId == null)
				{
					step += 4;   // no company: steps 1 to 4 do not exist
					continue;
				}
				var scopeRows = forCategory.Where(r => scopeIsCompany ? r.CompanyId == companyId : r.CompanyId == null).ToList();
				// exact, kind only, state only, category only
				foreach (var (useKind, useState) in new[] { (true, true), (true, false), (false, true), (false, false) })
				{
					step++;
					if ((useKind && kindId == null) || (useState && stateId == null))
					{
						continue;
					}
					var wantKind = useKind ? kindId : null;
					var wantState = useState ? stateId : null;
					var hit = scopeRows.FirstOrDefault(r => r.KindId == wantKind && r.StateId == wantState);
					if (hit != null)
					{
						return new MapIconResolution(hit, step);
					}
				}
			}
			return null;
		}
	}
}
