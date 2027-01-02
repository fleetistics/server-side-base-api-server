using System.Globalization;
using System.Text.RegularExpressions;
using api_server.OrgAssets;
using db_model.Inventory;
using db_model.OrgStructure;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public interface IAssemblyService
	{
		Task<AssemblyPageDto> ListAsync(int companyId, int userId, string? search, string? branch, int page, CancellationToken cancellationToken);
		Task<StockResult<AssemblyDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<StockResult<CreateAssemblyResultDto>> CreateAsync(int companyId, int userId, CreateAssemblyDto request, CancellationToken cancellationToken);
		Task<StockResult<AssemblyDto>> UpdateAsync(int companyId, int userId, int id, UpdateAssemblyDto request, CancellationToken cancellationToken);
		/// <summary>A kit that was ever checked out is archived; another one is deleted with its parts.</summary>
		Task<StockOutcome> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
	}

	public sealed partial class AssemblyService(IRepository repository, IStockService stock, IOrgAssetsService orgAssets, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IAssemblyService
	{
		public const int PageSize = 50;
		/// <summary>The advisory lock of a company's kit codes.</summary>
		private const int LockClass = 71_001;

		[GeneratedRegex("^[A-Z0-9._-]+$")]
		private static partial Regex CodePattern();

		/// <summary>The kits of the company that are not archived.</summary>
		private IQueryable<StockAssembly> Kits(api_server.OrgAccess.OrgReach reach) => access.OnUnits(reach, Kits(reach.CompanyId), a => a.OrgUnitId);

		private IQueryable<StockAssembly> Kits(int companyId) => repository.GetQueryable<StockAssembly>(a => a.CompanyId == companyId && a.ArchivedDate == null).AsNoTracking();

		private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		private static string Like(string value) => "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

		public async Task<AssemblyPageDto> ListAsync(int companyId, int userId, string? search, string? branch, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var kits = Kits(reach);
			if (Clean(search) is { } text)
			{
				var like = Like(text);
				kits = kits.Where(a => EF.Functions.ILike(a.Name, like, "\\") || EF.Functions.ILike(a.Code, like, "\\"));
			}
			if (branch == "none") kits = kits.Where(a => a.OrgUnitId == null);
			else if (int.TryParse(branch, NumberStyles.None, CultureInfo.InvariantCulture, out var unit)) kits = kits.Where(a => a.OrgUnitId == unit);
			var total = await kits.CountAsync(cancellationToken);
			var found = await kits.OrderBy(a => a.Name).ThenBy(a => a.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new AssemblyPageDto
			{
				Items = await ToDtosAsync(companyId, found, cancellationToken),
				Total = total,
				All = await Kits(reach).CountAsync(cancellationToken),
			};
		}

		public async Task<StockResult<AssemblyDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var kit = await Kits(reach).Where(a => a.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (kit == null) return StockOutcome.AssemblyNotFound;
			return new(StockOutcome.Done, (await ToDtosAsync(companyId, [kit], cancellationToken))[0]);
		}

		private async Task<List<AssemblyDto>> ToDtosAsync(int companyId, List<StockAssembly> kits, CancellationToken cancellationToken)
		{
			var ids = kits.Select(a => a.Id).ToList();
			var parts = await repository.GetQueryable<StockAssemblyPart>(p => ids.Contains(p.AssemblyId)).AsNoTracking().ToListAsync(cancellationToken);
			var itemIds = parts.Select(p => p.ItemId).Distinct().ToList();
			var items = await stock.ItemsAsync(companyId, itemIds, cancellationToken);
			var locations = await repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId).AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken);
			var units = await repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId).AsNoTracking().Select(u => new { u.Id, u.Name }).ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
			var checkouts = repository.GetQueryable<StockCheckout>(c => c.CompanyId == companyId).AsNoTracking();
			var used = await checkouts.Where(c => c.AssemblyId != null && ids.Contains(c.AssemblyId.Value))
				.GroupBy(c => c.AssemblyId!.Value).Select(g => new { Id = g.Key, Out = g.Sum(c => c.ReturnedDate == null ? c.Quantity : 0) })
				.ToDictionaryAsync(g => g.Id, g => g.Out, cancellationToken);
			var outInKits = await (from c in checkouts.Where(c => c.AssemblyId != null && c.ReturnedDate == null)
								   join p in repository.GetQueryable<StockCheckoutPart>(p => itemIds.Contains(p.ItemId)) on c.Id equals p.CheckoutId
								   group (long)p.Quantity * c.Quantity by p.ItemId into g
								   select new { ItemId = g.Key, Units = g.Sum() }).ToDictionaryAsync(g => g.ItemId, g => g.Units, cancellationToken);
			return kits.Select(a =>
			{
				var own = parts.Where(p => p.AssemblyId == a.Id).Select(p =>
				{
					var item = items[p.ItemId];
					return new AssemblyPartDto
					{
						ItemId = p.ItemId, Name = item.Name, PartNumber = item.PartNumber, LocationName = item.LocationName, HasPicture = item.HasPicture, Quantity = p.Quantity,
						OnHand = item.OnHand, UnitCost = item.UnitCost, OutInKits = outInKits.GetValueOrDefault(p.ItemId), Usable = item.Usable,
					};
				}).OrderBy(p => p.Name).ThenBy(p => p.ItemId).ToList();
				return new AssemblyDto
				{
					Id = a.Id, Name = a.Name, Code = a.Code, LocationId = a.LocationId, LocationName = a.LocationId is { } l ? locations.GetValueOrDefault(l) : null,
					OrgUnitId = a.OrgUnitId, OrgUnitName = a.OrgUnitId is { } u ? units.GetValueOrDefault(u) : null, Note = a.Note, Version = a.Version,
					UnitsPerKit = own.Sum(p => p.Quantity), KitValue = own.Sum(p => p.Quantity * p.UnitCost),
					Buildable = own.Count == 0 ? 0 : own.Min(p => p.Usable ? p.OnHand / p.Quantity : 0),
					OutNow = used.GetValueOrDefault(a.Id), EverCheckedOut = used.ContainsKey(a.Id), Parts = own,
				};
			}).ToList();
		}

		private sealed record Fields(string Name, string? Code, string? Note, List<AssemblyPartWriteDto> Parts);

		private async Task<(Fields Fields, Dictionary<string, string[]> Errors)> CheckAsync(int companyId, int userId, CreateAssemblyDto d, int? currentUnit, IReadOnlyCollection<int> kept, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			var name = Clean(d.Name);
			if (name == null) Bad("Name", "Enter a name.");
			else if (name.Length > CheckoutLimits.AssemblyName) Bad("Name", $"At most {CheckoutLimits.AssemblyName} characters.");
			var code = Clean(d.Code)?.ToUpperInvariant();
			if (code != null && (code.Length > CheckoutLimits.Code || !CodePattern().IsMatch(code))) Bad("Code", $"At most {CheckoutLimits.Code} characters: letters, digits, '-', '_' and '.'.");
			var note = Clean(d.Note);
			if (note?.Length > CheckoutLimits.Note) Bad("Note", $"At most {CheckoutLimits.Note} characters.");
			var parts = d.Parts ?? [];
			if (parts.Count is < 1 or > CheckoutLimits.Parts) Bad("Parts", $"A kit has 1 to {CheckoutLimits.Parts} items.");
			else if (parts.Any(p => p.Quantity is < 1 or > CheckoutLimits.PartUnits)) Bad("Parts", $"Enter 1 to {CheckoutLimits.PartUnits:N0} units for every item.");
			else if (parts.Select(p => p.ItemId).Distinct().Count() != parts.Count) Bad("Parts", "List every item once.");
			else
			{
				var items = await stock.ItemsAsync(companyId, parts.Select(p => p.ItemId).ToList(), cancellationToken);
				if (parts.Any(p => items.GetValueOrDefault(p.ItemId) is not { Usable: true })) Bad("Parts", "Every item must be one of your stock items, not archived and not a service.");
			}
			if (d.LocationId is { } location && !await repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId && l.Id == location).AnyAsync(cancellationToken))
				Bad("LocationId", "Choose a location of your company.");
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (!reach.IsAll && !reach.SeesUnit(d.OrgUnitId)) Bad("OrgUnitId", "Choose a branch or department of your level.");
			// A part the kit has already may stay; a new one is an item of the caller's level.
			if (d.Parts is { } asked && !await stock.SeesItemsAsync(companyId, userId, asked.Select(p => p.ItemId).Where(i => !kept.Contains(i)).ToList(), cancellationToken))
				Bad("Parts", "Every item must be one of your stock items, not archived and not a service.");
			// A branch that is not changed may stay, inactive or not.
			if (d.OrgUnitId is { } unit && unit != currentUnit && await orgAssets.CheckBranchAsync(companyId, unit, true, cancellationToken) != BranchCheck.Ok)
				Bad("OrgUnitId", "Choose an active branch of your company.");
			return (new Fields(name ?? "", code, note, parts), errors);
		}

		private Task LockCodesAsync(int companyId, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);

		private Task<bool> CodeTakenAsync(int companyId, string code, int exceptId, CancellationToken cancellationToken) =>
			Kits(companyId).AnyAsync(a => a.Code == code && a.Id != exceptId, cancellationToken);

		private async Task<string> FreeCodeAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var code = $"ASM-{id}";
			for (var n = 2; await CodeTakenAsync(companyId, code, id, cancellationToken); n++) code = $"ASM-{id}-{n}";
			return code;
		}

		private static StockResult<T> CodeTaken<T>(string code) => StockResult<T>.Field("Code", $"The code {code} is already used.", StockOutcome.AssemblyCodeTaken);

		private async Task SavePartsAsync(int assemblyId, List<AssemblyPartWriteDto> parts, CancellationToken cancellationToken)
		{
			foreach (var part in parts) repository.Create(new StockAssemblyPart { AssemblyId = assemblyId, ItemId = part.ItemId, Quantity = part.Quantity });
			await repository.SaveAsync(cancellationToken);
		}

		public async Task<StockResult<CreateAssemblyResultDto>> CreateAsync(int companyId, int userId, CreateAssemblyDto request, CancellationToken cancellationToken)
		{
			var (fields, errors) = await CheckAsync(companyId, userId, request, null, [], cancellationToken);
			if (errors.Count > 0) return new(StockOutcome.Invalid, Errors: errors);

			return await StockTransactions.RunAsync<StockResult<CreateAssemblyResultDto>>(repository, async () =>
			{
				await LockCodesAsync(companyId, cancellationToken);
				if (fields.Code != null && await CodeTakenAsync(companyId, fields.Code, 0, cancellationToken)) return (CodeTaken<CreateAssemblyResultDto>(fields.Code), false);
				var kit = new StockAssembly
				{
					// A code of our own needs the id, which the insert gives.
					CompanyId = companyId, Name = fields.Name, Code = fields.Code ?? "~" + Guid.NewGuid().ToString("N"), Note = fields.Note,
					LocationId = request.LocationId, OrgUnitId = request.OrgUnitId, CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime,
				};
				repository.Create(kit);
				await repository.SaveAsync(cancellationToken);
				if (fields.Code == null) kit.Code = await FreeCodeAsync(companyId, kit.Id, cancellationToken);
				await SavePartsAsync(kit.Id, fields.Parts, cancellationToken);
				return (new StockResult<CreateAssemblyResultDto>(StockOutcome.Done, new CreateAssemblyResultDto { Id = kit.Id }), true);
			}, cancellationToken);
		}

		public async Task<StockResult<AssemblyDto>> UpdateAsync(int companyId, int userId, int id, UpdateAssemblyDto request, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var current = await Kits(reach).Where(a => a.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (current == null) return StockOutcome.AssemblyNotFound;
			var (fields, errors) = await CheckAsync(companyId, userId, request, current.OrgUnitId, await repository.GetQueryable<StockAssemblyPart>(p => p.AssemblyId == id).Select(p => p.ItemId).ToListAsync(cancellationToken), cancellationToken);
			if (errors.Count > 0) return new(StockOutcome.Invalid, Errors: errors);

			var result = await StockTransactions.RunAsync<StockResult<AssemblyDto>>(repository, async () =>
			{
				await LockCodesAsync(companyId, cancellationToken);
				var kit = await CheckoutStock.LockAssemblyAsync(repository, companyId, id, cancellationToken);
				if (kit == null || kit.ArchivedDate != null || !(await access.ReachAsync(companyId, userId, cancellationToken)).SeesUnit(kit.OrgUnitId)) return (StockOutcome.AssemblyNotFound, false);
				if (kit.Version != request.Version) return (StockOutcome.AssemblyChanged, false);
				if (fields.Code != null && await CodeTakenAsync(companyId, fields.Code, id, cancellationToken)) return (CodeTaken<AssemblyDto>(fields.Code), false);
				kit.Name = fields.Name;
				kit.Code = fields.Code ?? await FreeCodeAsync(companyId, id, cancellationToken);
				kit.Note = fields.Note;
				kit.LocationId = request.LocationId;
				kit.OrgUnitId = request.OrgUnitId;
				kit.Version++;
				// The check-outs keep their own parts.
				await repository.DbContext.Set<StockAssemblyPart>().Where(p => p.AssemblyId == id).ExecuteDeleteAsync(cancellationToken);
				await SavePartsAsync(id, fields.Parts, cancellationToken);
				return (StockOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == StockOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		public Task<StockOutcome> DeleteAsync(int companyId, int userId, int id, CancellationToken cancellationToken) =>
			StockTransactions.RunAsync(repository, async () =>
			{
				var kit = await CheckoutStock.LockAssemblyAsync(repository, companyId, id, cancellationToken);
				if (kit == null || kit.ArchivedDate != null || !(await access.ReachAsync(companyId, userId, cancellationToken)).SeesUnit(kit.OrgUnitId)) return (StockOutcome.AssemblyNotFound, false);
				if (await repository.GetQueryable<StockCheckout>(c => c.CompanyId == companyId && c.AssemblyId == id).AnyAsync(cancellationToken))
				{
					kit.ArchivedDate = time.GetUtcNow().UtcDateTime;
					kit.Version++;
					await repository.SaveAsync(cancellationToken);
				}
				// The parts go with it (the foreign key).
				else await repository.DbContext.Set<StockAssembly>().Where(a => a.Id == id && a.CompanyId == companyId).ExecuteDeleteAsync(cancellationToken);
				return (StockOutcome.Done, true);
			}, cancellationToken);
	}
}
