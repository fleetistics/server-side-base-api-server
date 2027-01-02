using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using api_server.OrgAssets;
using db_model.Assets;
using db_model.BillingManagement;
using db_model.Companies;
using db_model.Contacts;
using db_model.Inventory;
using db_model.OrgStructure;
using db_model.UserManagement;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.Inventory
{
	public sealed record StockReorderItem(int Id, string Name, string PartNumber, string? Vendor, int? OnHand, int? ReorderPoint, long OnOrder, int? MinOrder, decimal UnitCost, bool OnBackorder);
	/// <summary>The filters of the stock list. <c>Branch</c> is a unit id or "none".</summary>
	public sealed record StockQuery(string? Search, short? TypeId, short? StatusId, short? StateId, int? LocationId, string? Branch, bool Attention, bool Archived, string? Show = null);

	public interface IStockService
	{
		Task<StockPageDto> ListAsync(int companyId, int userId, StockQuery query, int page, CancellationToken cancellationToken);
		Task<StockSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>Every item that is not archived, by name.</summary>
		Task<List<StockRowDto>> CurrentAsync(int companyId, int userId, CancellationToken cancellationToken);
		/// <summary>The items that need attention, by name: exactly those of the list's "attention" filter.</summary>
		Task<List<StockReorderItem>> ReorderAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<byte[]> ExportAsync(int companyId, int userId, StockQuery query, CancellationToken cancellationToken);
		Task<StockResult<StockItemDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<StockResult<CreateStockItemResultDto>> CreateAsync(int companyId, int userId, CreateStockItemDto request, CancellationToken cancellationToken);
		Task<StockResult<StockItemDto>> UpdateAsync(int companyId, int userId, int id, UpdateStockItemDto request, CancellationToken cancellationToken);
		Task<StockResult<StockItemDto>> ArchiveAsync(int companyId, int userId, int id, int version, bool archive, CancellationToken cancellationToken);
		Task<StockResult<AdjustStockResultDto>> AdjustAsync(int companyId, int userId, int id, AdjustStockDto request, CancellationToken cancellationToken);
		/// <summary>The movements of one item, or with no item the adjustments log of the company.</summary>
		Task<StockResult<StockMovementPageDto>> MovementsAsync(int companyId, int userId, int? itemId, int page, CancellationToken cancellationToken);
		Task<List<StockProductOptionDto>> ProductsAsync(int companyId, string? search, CancellationToken cancellationToken);
		Task<List<StockVendorOptionDto>> VendorsAsync(int companyId, int userId, string? search, CancellationToken cancellationToken);
		Task<List<StockLocationDto>> LocationsAsync(int companyId, CancellationToken cancellationToken);
		/// <summary>Adds a location, or renames the one with <paramref name="id"/>.</summary>
		Task<StockResult<StockLocationDto>> SaveLocationAsync(int companyId, int? id, SaveStockLocationDto request, CancellationToken cancellationToken);
		/// <summary>The not archived items per status, and those with the highest value.</summary>
		Task<(Dictionary<short, int> Statuses, List<StockRowDto> HighestValue)> BreakdownAsync(int companyId, int userId, int top, CancellationToken cancellationToken);
		Task<StockFleetAssetPageDto> FleetAssetsAsync(int companyId, int userId, string? search, int page, CancellationToken cancellationToken);
		/// <summary>Whether every one of the items is of the caller's level.</summary>
		Task<bool> SeesItemsAsync(int companyId, int userId, IReadOnlyCollection<int> ids, CancellationToken cancellationToken);
		/// <summary>The company's items with these ids, archived ones included.</summary>
		Task<Dictionary<int, StockItemInfo>> ItemsAsync(int companyId, IReadOnlyCollection<int> ids, CancellationToken cancellationToken);
		/// <summary>The first items that can be checked out: not archived and not a service.</summary>
		Task<List<CheckoutItemOptionDto>> CheckoutItemsAsync(int companyId, int userId, string? search, CancellationToken cancellationToken);
		/// <summary>With ids: exactly those items, archived ones included. Without: the first ones that can be ordered, services among them.</summary>
		Task<List<VendorOrderItemDto>> OrderItemsAsync(int companyId, int userId, IReadOnlyCollection<int>? ids, string? search, CancellationToken cancellationToken);
		/// <summary>The name of a vendor the user can choose, or null.</summary>
		Task<string?> VendorNameAsync(int companyId, int userId, int vendorId, CancellationToken cancellationToken);
	}

	public sealed partial class StockService(IRepository repository, IStockMovementService movements, IOrgAssetsService orgAssets, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IStockService
	{
		public const int PageSize = 50;
		private const int MovementPageSize = 20;
		private const int Options = 20;
		/// <summary>The advisory lock of a company's part numbers and location names.</summary>
		private const int LockClass = 68_001;

		[GeneratedRegex("^[A-Za-z0-9._-]+$")]
		private static partial Regex PartNumberPattern();

		private sealed class Row
		{
			public StockItem Item { get; set; } = default!;
			public string Name { get; set; } = default!;
			public string PartNumber { get; set; } = default!;
			public string? Description { get; set; }
			public string? LocationName { get; set; }
			public string? OrgUnitName { get; set; }
			public bool HasPicture { get; set; }
		}

		/// <summary>The stored items of the caller's level.</summary>
		private IQueryable<StockItem> Items(api_server.OrgAccess.OrgReach reach) =>
			access.OnUnits(reach, repository.GetQueryable<StockItem>(i => i.CompanyId == reach.CompanyId), i => i.OrgUnitId).AsNoTracking();

		/// <summary>Every item of the company, or with a reach only those of the caller's level; a linked one takes name, part number and description from its product.</summary>
		private IQueryable<Row> Rows(int companyId, api_server.OrgAccess.OrgReach? reach = null)
		{
			var files = repository.GetQueryable<StockItemFile>(f => f.CompanyId == companyId && f.KindId == StockItemFileKind.Picture);
			return from i in (reach == null ? repository.GetQueryable<StockItem>(i => i.CompanyId == companyId).AsNoTracking() : Items(reach))
				join p in repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId) on i.ProductId equals (int?)p.Id into products
				from p in products.DefaultIfEmpty()
				join l in repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId) on i.LocationId equals (int?)l.Id into locations
				from l in locations.DefaultIfEmpty()
				join u in repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId) on i.OrgUnitId equals (int?)u.Id into units
				from u in units.DefaultIfEmpty()
				select new Row
				{
					Item = i,
					Name = p == null ? i.Name! : p.Name,
					// The SKU's collation is non-deterministic, which LIKE cannot work with (the same in the two pickers).
					PartNumber = p == null ? i.PartNumber! : EF.Functions.Collate(p.Sku, "default").ToUpper(),
					Description = p == null ? i.Description : p.Description,
					LocationName = l == null ? null : l.Name,
					OrgUnitName = u == null ? null : u.Name,
					HasPicture = files.Any(f => f.ItemId == i.Id),
				};
		}

		private static IQueryable<Row> Attention(IQueryable<Row> rows) => rows.Where(r => r.Item.ArchivedDate == null && (r.Item.StatusId == StockItemStatus.OnBackorder
			|| (r.Item.Quantity != null && (r.Item.Quantity == 0 || (r.Item.ReorderPoint != null && r.Item.Quantity <= r.Item.ReorderPoint)))));

		/// <summary>The items the Units On Hand and Inventory Value figures add up; the list filters by the same condition.</summary>
		private static IQueryable<Row> Shown(IQueryable<Row> rows, string? show) => show switch
		{
			"on-hand" => rows.Where(r => r.Item.Quantity > 0),
			"valued" => rows.Where(r => r.Item.Quantity > 0 && r.Item.UnitCost > 0),
			_ => rows,
		};

		private static bool NeedsAttention(StockItem i) => i.ArchivedDate == null && (i.StatusId == StockItemStatus.OnBackorder
			|| (i.Quantity is { } q && (q == 0 || (i.ReorderPoint is { } point && q <= point))));

		private static string Like(string value) => "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

		private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		private IQueryable<Row> Filtered(api_server.OrgAccess.OrgReach reach, StockQuery query)
		{
			var rows = Rows(reach.CompanyId, reach);
			rows = query.Archived ? rows.Where(r => r.Item.ArchivedDate != null) : rows.Where(r => r.Item.ArchivedDate == null);
			if (Clean(query.Search) is { } search)
			{
				var like = Like(search);
				rows = rows.Where(r => EF.Functions.ILike(r.Name, like, "\\") || EF.Functions.ILike(r.PartNumber, like, "\\") || (r.Description != null && EF.Functions.ILike(r.Description, like, "\\")));
			}
			if (query.TypeId is { } type) rows = rows.Where(r => r.Item.TypeId == type);
			if (query.StatusId is { } status) rows = rows.Where(r => r.Item.StatusId == status);
			if (query.StateId is { } state) rows = rows.Where(r => r.Item.StateId == state);
			if (query.LocationId is { } location) rows = rows.Where(r => r.Item.LocationId == location);
			if (query.Branch == "none") rows = rows.Where(r => r.Item.OrgUnitId == null);
			else if (int.TryParse(query.Branch, NumberStyles.None, CultureInfo.InvariantCulture, out var branch)) rows = rows.Where(r => r.Item.OrgUnitId == branch);
			rows = Shown(rows, query.Show);
			return query.Attention ? Attention(rows) : rows;
		}

		private static IQueryable<Row> Ordered(IQueryable<Row> rows) => rows.OrderBy(r => r.Name).ThenBy(r => r.Item.Id);

		private static StockRowDto ToRow(Row r) => new()
		{
			Id = r.Item.Id, Name = r.Name, TypeId = r.Item.TypeId, Description = r.Description, PartNumber = r.PartNumber, UnitCost = r.Item.UnitCost,
			Quantity = r.Item.Quantity, Value = r.Item.Quantity * r.Item.UnitCost, LocationName = r.LocationName, OrgUnitName = r.OrgUnitName,
			StatusId = r.Item.StatusId, StateId = r.Item.StateId, NeedsAttention = NeedsAttention(r.Item), IsArchived = r.Item.ArchivedDate != null, HasPicture = r.HasPicture,
		};

		public async Task<StockPageDto> ListAsync(int companyId, int userId, StockQuery query, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var rows = Filtered(reach, query);
			var total = await rows.CountAsync(cancellationToken);
			var items = await Ordered(rows).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new StockPageDto
			{
				Items = items.Select(ToRow).ToList(),
				Total = total,
				All = await Items(reach).Where(i => i.ArchivedDate == null).CountAsync(cancellationToken),
			};
		}

		public async Task<List<StockRowDto>> CurrentAsync(int companyId, int userId, CancellationToken cancellationToken) =>
			(await Ordered(Filtered(await access.ReachAsync(companyId, userId, cancellationToken), new StockQuery(null, null, null, null, null, null, false, false))).ToListAsync(cancellationToken)).Select(ToRow).ToList();

		public async Task<List<StockReorderItem>> ReorderAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var rows = await Ordered(Attention(Rows(companyId, reach))).ToListAsync(cancellationToken);
			var vendorIds = rows.Where(r => r.Item.VendorCompanyId != null).Select(r => r.Item.VendorCompanyId!.Value).Distinct().ToList();
			var vendors = await repository.GetQueryable<Company>(c => vendorIds.Contains(c.Id)).AsNoTracking().Select(c => new { c.Id, c.Name }).ToListAsync(cancellationToken);
			var names = vendors.ToDictionary(c => c.Id, c => (string?)c.Name);
			var onOrder = await VendorOrderStock.UnitsOnOrderByItemAsync(repository, companyId, cancellationToken);
			return rows.Select(r => new StockReorderItem(r.Item.Id, r.Name, r.PartNumber, r.Item.VendorCompanyId is { } vendor ? names.GetValueOrDefault(vendor) : null, r.Item.Quantity,
				r.Item.ReorderPoint, onOrder.GetValueOrDefault(r.Item.Id), r.Item.MinOrder, r.Item.UnitCost, r.Item.StatusId == StockItemStatus.OnBackorder)).ToList();
		}

		public async Task<StockSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var items = Items(reach).Where(i => i.ArchivedDate == null);
			var current = Rows(companyId, reach).Where(r => r.Item.ArchivedDate == null);
			return new StockSummaryDto
			{
				Items = await items.CountAsync(cancellationToken),
				UnitsOnHand = await Shown(current, "on-hand").SumAsync(r => (long)(r.Item.Quantity ?? 0), cancellationToken),
				InventoryValue = await Shown(current, "valued").SumAsync(r => (r.Item.Quantity ?? 0) * r.Item.UnitCost, cancellationToken),
				NeedsAttention = await Attention(Rows(companyId, reach)).CountAsync(cancellationToken),
			};
		}

		public async Task<(Dictionary<short, int> Statuses, List<StockRowDto> HighestValue)> BreakdownAsync(int companyId, int userId, int top, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var statuses = await Items(reach).Where(i => i.ArchivedDate == null)
				.GroupBy(i => i.StatusId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
			var highest = await Rows(companyId, reach).Where(r => r.Item.ArchivedDate == null && r.Item.Quantity > 0 && r.Item.UnitCost > 0)
				.OrderByDescending(r => r.Item.Quantity * r.Item.UnitCost).ThenBy(r => r.Item.Id).Take(top).ToListAsync(cancellationToken);
			return (statuses, highest.Select(ToRow).ToList());
		}

		private static readonly string[] TypeNames = ["Product", "Service", "Equipment"];
		private static readonly string[] StatusNames = ["In Stock", "On Order", "On Backorder", "On Rental", "In Field"];
		private static readonly string[] StateNames = ["NA", "Operational", "Out of Service", "End of Life"];

		internal static string CsvField(string? value)
		{
			var s = value ?? "";
			if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r') s = "'" + s;
			return s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
		}

		public async Task<byte[]> ExportAsync(int companyId, int userId, StockQuery query, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var rows = await Ordered(Filtered(reach, query)).ToListAsync(cancellationToken);
			var csv = new StringBuilder("Name,Type,Description,Part Number,Cost,Quantity,Value,Location,Branch,Status,State\r\n");
			foreach (var r in rows.Select(ToRow))
			{
				csv.AppendJoin(',', new[]
				{
					r.Name, TypeNames[r.TypeId - 1], r.Description, r.PartNumber, r.UnitCost.ToString("0.00", CultureInfo.InvariantCulture),
					r.Quantity?.ToString(CultureInfo.InvariantCulture), r.Value?.ToString("0.00", CultureInfo.InvariantCulture), r.LocationName, r.OrgUnitName,
					StatusNames[r.StatusId - 1], StateNames[r.StateId - 1],
				}.Select(CsvField)).Append("\r\n");
			}
			// With the byte order mark, so that a spreadsheet reads it as UTF-8.
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}

		public async Task<StockResult<StockItemDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var row = await Rows(companyId, reach).Where(r => r.Item.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (row == null) return StockOutcome.StockItemNotFound;
			var item = row.Item;
			var vendor = item.VendorCompanyId == null ? null
				: await repository.GetQueryable<Company>(c => c.Id == item.VendorCompanyId).AsNoTracking().Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
			var files = await repository.GetQueryable<StockItemFile>(f => f.CompanyId == companyId && f.ItemId == id).AsNoTracking().OrderBy(f => f.KindId)
				.Select(f => new StockFileDto { KindId = f.KindId, Name = f.OriginalName, ContentType = f.ContentType, SizeBytes = f.SizeBytes, CreationDate = f.CreationDate })
				.ToListAsync(cancellationToken);
			return new(StockOutcome.Done, new StockItemDto
			{
				Id = item.Id, ProductId = item.ProductId, Name = row.Name, PartNumber = row.PartNumber, Description = row.Description, TypeId = item.TypeId,
				UnitCost = item.UnitCost, Quantity = item.Quantity, LocationId = item.LocationId, LocationName = row.LocationName, OrgUnitId = item.OrgUnitId,
				OrgUnitName = row.OrgUnitName, StatusId = item.StatusId, StateId = item.StateId, VendorCompanyId = item.VendorCompanyId, VendorName = vendor,
				ReorderPoint = item.ReorderPoint, MinOrder = item.MinOrder, BundleQuantity = item.BundleQuantity, BundlePrice = item.BundlePrice,
				CreationDate = item.CreationDate, ArchivedDate = item.ArchivedDate, Version = item.Version, Files = files,
			});
		}

		/// <summary>The checks of the fields that create and edit share. <paramref name="own"/>: name, description and type are the item's own.</summary>
		private async Task<Dictionary<string, string[]>> CheckAsync(int companyId, int userId, StockItemFieldsDto d, bool own, int? currentVendor, int? currentUnit, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);
			if (own)
			{
				var name = Clean(d.Name);
				if (name == null) Bad("Name", "Enter a name.");
				else if (name.Length > StockLimits.Name) Bad("Name", $"At most {StockLimits.Name} characters.");
				if (Clean(d.Description)?.Length > StockLimits.Description) Bad("Description", $"At most {StockLimits.Description} characters.");
				if (d.TypeId is < StockItemType.Product or > StockItemType.Equipment) Bad("TypeId", "Choose a type.");
			}
			if (d.UnitCost < 0 || d.UnitCost > StockLimits.Money) Bad("UnitCost", "Enter an amount of 0 or more.");
			if (d.BundlePrice is < 0 || d.BundlePrice > StockLimits.Money) Bad("BundlePrice", "Enter an amount of 0 or more.");
			if (d.StatusId is < StockItemStatus.InStock or > StockItemStatus.InField) Bad("StatusId", "Choose a status.");
			if (d.StateId is < StockItemState.NotApplicable or > StockItemState.EndOfLife) Bad("StateId", "Choose a state.");
			if (d.ReorderPoint is < 0 or > StockLimits.Count) Bad("ReorderPoint", $"Enter a number from 0 to {StockLimits.Count:N0}.");
			if (d.MinOrder is < 0 or > StockLimits.Count) Bad("MinOrder", $"Enter a number from 0 to {StockLimits.Count:N0}.");
			if (d.BundleQuantity is < 0 or > StockLimits.Count) Bad("BundleQuantity", $"Enter a number from 0 to {StockLimits.Count:N0}.");
			if (d.LocationId is { } location && !await repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId && l.Id == location).AnyAsync(cancellationToken))
				Bad("LocationId", "Choose a location of your company.");
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (!reach.IsAll && !reach.SeesUnit(d.OrgUnitId)) Bad("OrgUnitId", "Choose a branch or department of your level.");
			// A branch that is not changed may stay, inactive or not.
			if (d.OrgUnitId is { } unit && unit != currentUnit && await orgAssets.CheckBranchAsync(companyId, unit, true, cancellationToken) != BranchCheck.Ok)
				Bad("OrgUnitId", "Choose an active branch of your company.");
			if (d.VendorCompanyId is { } vendor && vendor != currentVendor && !await Vendors(companyId, userId).AnyAsync(v => v.Id == vendor, cancellationToken))
				Bad("VendorCompanyId", "Choose a vendor from your contacts.");
			return errors;
		}

		private static void Apply(StockItem item, StockItemFieldsDto d)
		{
			item.UnitCost = Math.Round(d.UnitCost, 2);
			item.LocationId = d.LocationId;
			item.OrgUnitId = d.OrgUnitId;
			item.StatusId = d.StatusId;
			item.StateId = d.StateId;
			item.VendorCompanyId = d.VendorCompanyId;
			item.ReorderPoint = d.ReorderPoint;
			item.MinOrder = d.MinOrder;
			item.BundleQuantity = d.BundleQuantity;
			item.BundlePrice = d.BundlePrice is { } price ? Math.Round(price, 2) : null;
		}

		private Task LockCompanyAsync(int companyId, CancellationToken cancellationToken) =>
			repository.DbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockClass}, {companyId})", cancellationToken);

		/// <summary>Whether an own part number or the SKU of a linked item is this one (upper case).</summary>
		private async Task<bool> PartNumberTakenAsync(int companyId, string partNumber, CancellationToken cancellationToken) =>
			await repository.GetQueryable<StockItem>(i => i.CompanyId == companyId && i.PartNumber == partNumber).AnyAsync(cancellationToken)
			|| await (from i in repository.GetQueryable<StockItem>(i => i.CompanyId == companyId)
					  join p in repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId) on i.ProductId equals (int?)p.Id
					  where p.Sku.ToUpper() == partNumber
					  select i.Id).AnyAsync(cancellationToken);

		public async Task<StockResult<CreateStockItemResultDto>> CreateAsync(int companyId, int userId, CreateStockItemDto request, CancellationToken cancellationToken)
		{
			var own = request.ProductId == null;
			var errors = await CheckAsync(companyId, userId, request, own, null, null, cancellationToken);
			string? partNumber = null;
			var type = request.TypeId;
			if (own)
			{
				partNumber = Clean(request.PartNumber)?.ToUpperInvariant();
				if (partNumber != null && (partNumber.Length > StockLimits.PartNumber || !PartNumberPattern().IsMatch(partNumber)))
					errors["PartNumber"] = [$"At most {StockLimits.PartNumber} characters: letters, digits, '-', '_' and '.'."];
			}
			else
			{
				var product = await (from p in repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && p.Id == request.ProductId && p.IsActive).AsNoTracking()
									 join c in repository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
									 select new { p.Sku, c.IsPhysical }).SingleOrDefaultAsync(cancellationToken);
				if (product == null) errors["ProductId"] = ["Choose an active product of the catalog."];
				else
				{
					type = product.IsPhysical ? StockItemType.Product : StockItemType.Service;
					partNumber = product.Sku.ToUpperInvariant();
				}
			}
			var service = type == StockItemType.Service;
			var quantity = service ? 0 : request.Quantity ?? 0;
			if (quantity is < 0 or > StockLimits.AdjustQuantity) errors["Quantity"] = [$"Enter a number from 0 to {StockLimits.AdjustQuantity:N0}."];
			if (errors.Count > 0) return new(StockOutcome.Invalid, Errors: errors);

			return await StockTransactions.RunAsync<StockResult<CreateStockItemResultDto>>(repository, async () =>
			{
				await LockCompanyAsync(companyId, cancellationToken);
				if (!own && await repository.GetQueryable<StockItem>(i => i.CompanyId == companyId && i.ProductId == request.ProductId).AnyAsync(cancellationToken))
					return (StockResult<CreateStockItemResultDto>.Field("ProductId", "This product is already in stock. An archived item can be restored.", StockOutcome.ProductAlreadyInStock), false);
				if (partNumber != null && await PartNumberTakenAsync(companyId, partNumber, cancellationToken))
					return (StockResult<CreateStockItemResultDto>.Field(own ? "PartNumber" : "ProductId", $"The part number {partNumber} is already used.", StockOutcome.PartNumberTaken), false);

				var item = new StockItem
				{
					CompanyId = companyId, ProductId = request.ProductId, TypeId = type, Quantity = service ? null : 0,
					Name = own ? Clean(request.Name) : null, Description = own ? Clean(request.Description) : null,
					// A number of our own needs the id, which the insert gives.
					PartNumber = own ? partNumber ?? "~" + Guid.NewGuid().ToString("N") : null,
					CreatedByUserId = userId, CreationDate = time.GetUtcNow().UtcDateTime,
				};
				Apply(item, request);
				repository.Create(item);
				await repository.SaveAsync(cancellationToken);
				if (own && partNumber == null)
				{
					var generated = $"PART-{item.Id}";
					for (var n = 2; await PartNumberTakenAsync(companyId, generated, cancellationToken); n++) generated = $"PART-{item.Id}-{n}";
					item.PartNumber = generated;
					await repository.SaveAsync(cancellationToken);
				}
				if (quantity > 0)
				{
					var moved = await movements.MoveAsync(companyId, userId, [new StockMove(item.Id, quantity, StockMovementType.Opening, "New item")], cancellationToken);
					if (moved.Outcome != StockOutcome.Done) throw new InvalidOperationException($"The opening movement was refused: {moved.Outcome}.");
				}
				return (new StockResult<CreateStockItemResultDto>(StockOutcome.Done, new CreateStockItemResultDto { Id = item.Id }), true);
			}, cancellationToken);
		}

		/// <summary>The item of the company with its row locked to the end of the transaction, or null.</summary>
		private async Task<StockItem?> LockItemAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			await repository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM stock_item WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
				""").ToListAsync(cancellationToken);
			return await repository.GetQueryable<StockItem>(i => i.Id == id && i.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
		}

		public async Task<StockResult<StockItemDto>> UpdateAsync(int companyId, int userId, int id, UpdateStockItemDto request, CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<StockResult<StockItemDto>>(repository, async () =>
			{
				var item = await LockItemAsync(companyId, id, cancellationToken);
				if (item == null || !(await access.ReachAsync(companyId, userId, cancellationToken)).SeesUnit(item.OrgUnitId)) return (StockOutcome.StockItemNotFound, false);
				if (item.Version != request.Version) return (StockOutcome.ItemChanged, false);
				var own = item.ProductId == null;
				var errors = await CheckAsync(companyId, userId, request, own, item.VendorCompanyId, item.OrgUnitId, cancellationToken);
				if (errors.Count > 0) return (new StockResult<StockItemDto>(StockOutcome.Invalid, Errors: errors), false);
				if (own)
				{
					var toService = request.TypeId == StockItemType.Service;
					// The item's row is locked, so no check-out can come in between.
					if (toService && await CheckoutStock.UnitsOutAsync(repository, companyId, id, cancellationToken) is > 0 and var units)
						return (new StockResult<StockItemDto>(StockOutcome.UnitsOut, Message: CheckoutStock.UnitsOutMessage(units)), false);
					if (toService && item.Quantity != null && await VendorOrderStock.UnitsOnOrderAsync(repository, companyId, id, cancellationToken) is > 0 and var ordered)
						return (new StockResult<StockItemDto>(StockOutcome.UnitsOnOrder, Message: VendorOrderStock.UnitsOnOrderMessage(ordered)), false);
					if (toService && item.Quantity > 0) return (StockResult<StockItemDto>.Field("TypeId", $"Only an item without stock can become a service: {item.Quantity} on hand.", StockOutcome.StockLeft), false);
					// A service has no quantity; an item that was one starts at nothing.
					if (toService) item.Quantity = null;
					else item.Quantity ??= 0;
					item.TypeId = request.TypeId;
					item.Name = Clean(request.Name);
					item.Description = Clean(request.Description);
				}
				Apply(item, request);
				item.Version++;
				await repository.SaveAsync(cancellationToken);
				return (StockOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == StockOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		public async Task<StockResult<StockItemDto>> ArchiveAsync(int companyId, int userId, int id, int version, bool archive, CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<StockResult<StockItemDto>>(repository, async () =>
			{
				var item = await LockItemAsync(companyId, id, cancellationToken);
				if (item == null || !(await access.ReachAsync(companyId, userId, cancellationToken)).SeesUnit(item.OrgUnitId)) return (StockOutcome.StockItemNotFound, false);
				if (item.Version != version) return (StockOutcome.ItemChanged, false);
				if (archive == (item.ArchivedDate != null)) return (StockOutcome.Done, false);
				if (archive && await CheckoutStock.UnitsOutAsync(repository, companyId, id, cancellationToken) is > 0 and var units)
					return (new StockResult<StockItemDto>(StockOutcome.UnitsOut, Message: CheckoutStock.UnitsOutMessage(units)), false);
				if (archive && item.Quantity != null && await VendorOrderStock.UnitsOnOrderAsync(repository, companyId, id, cancellationToken) is > 0 and var ordered)
					return (new StockResult<StockItemDto>(StockOutcome.UnitsOnOrder, Message: VendorOrderStock.UnitsOnOrderMessage(ordered)), false);
				if (archive && item.Quantity > 0) return (new StockResult<StockItemDto>(StockOutcome.StockLeft, Message: $"Remove the stock first: {item.Quantity} on hand."), false);
				item.ArchivedDate = archive ? time.GetUtcNow().UtcDateTime : null;
				item.Version++;
				await repository.SaveAsync(cancellationToken);
				return (StockOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == StockOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		public async Task<StockResult<AdjustStockResultDto>> AdjustAsync(int companyId, int userId, int id, AdjustStockDto request, CancellationToken cancellationToken)
		{
			if (request.TypeId is < StockMovementType.Return or > StockMovementType.Slippage) return StockResult<AdjustStockResultDto>.Field("TypeId", "Choose a reason.");
			if (request.Quantity is < 1 or > StockLimits.AdjustQuantity) return StockResult<AdjustStockResultDto>.Field("Quantity", $"Enter a whole number from 1 to {StockLimits.AdjustQuantity:N0}.");
			var note = Clean(request.Note);
			if (note?.Length > StockLimits.Note) return StockResult<AdjustStockResultDto>.Field("Note", $"At most {StockLimits.Note} characters.");
			var change = request.TypeId == StockMovementType.Return ? request.Quantity : -request.Quantity;

			return await StockTransactions.RunAsync<StockResult<AdjustStockResultDto>>(repository, async () =>
			{
				if (!await SeesItemsAsync(companyId, userId, [id], cancellationToken)) return (StockOutcome.StockItemNotFound, false);
				var moved = await movements.MoveAsync(companyId, userId, [new StockMove(id, change, request.TypeId, "Adjustment", Note: note)], cancellationToken);
				return moved.Outcome switch
				{
					StockOutcome.Done => (new(StockOutcome.Done, new AdjustStockResultDto { Quantity = moved.Quantities![id] }), true),
					StockOutcome.NotEnoughStock => (new(StockOutcome.NotEnoughStock, Message: $"Only {moved.OnHand} on hand."), false),
					StockOutcome.Invalid => (StockResult<AdjustStockResultDto>.Field("Quantity", $"An item holds at most {StockLimits.Quantity:N0} units."), false),
					_ => (moved.Outcome, false),
				};
			}, cancellationToken);
		}

		public async Task<StockResult<StockMovementPageDto>> MovementsAsync(int companyId, int userId, int? itemId, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			if (itemId is { } wanted && !await Items(reach).Where(i => i.Id == wanted).AnyAsync(cancellationToken))
				return StockOutcome.StockItemNotFound;
			var movementsOf = repository.GetQueryable<StockMovement>(m => m.CompanyId == companyId).AsNoTracking();
			movementsOf = itemId is { } one ? movementsOf.Where(m => m.ItemId == one) : movementsOf.Where(m => m.TypeId != StockMovementType.Opening && m.TypeId <= StockMovementType.Slippage);
			if (!reach.IsAll)
			{
				var seen = Items(reach).Select(i => i.Id);
				movementsOf = movementsOf.Where(m => seen.Contains(m.ItemId));
			}
			var total = await movementsOf.CountAsync(cancellationToken);
			var rows = await (from m in movementsOf
							  join i in repository.GetQueryable<StockItem>(i => i.CompanyId == companyId) on m.ItemId equals i.Id
							  join p in repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId) on i.ProductId equals (int?)p.Id into products
							  from p in products.DefaultIfEmpty()
							  join u in repository.GetQueryable<User>() on m.UserId equals u.Id
							  orderby m.Id descending
							  select new StockMovementDto
							  {
								  Id = m.Id, ItemId = m.ItemId, ItemName = p == null ? i.Name! : p.Name, Change = m.Change, Before = m.Before, After = m.After,
								  TypeId = m.TypeId, Source = m.Source, Reference = m.Reference, Note = m.Note, By = u.DisplayName, Date = m.Date,
							  }).Skip((page - 1) * MovementPageSize).Take(MovementPageSize).ToListAsync(cancellationToken);
			return new(StockOutcome.Done, new StockMovementPageDto { Items = rows, Total = total });
		}

		public async Task<List<StockProductOptionDto>> ProductsAsync(int companyId, string? search, CancellationToken cancellationToken)
		{
			var taken = repository.GetQueryable<StockItem>(i => i.CompanyId == companyId && i.ProductId != null);
			var products = repository.GetQueryable<Product>(p => p.SellerCompanyId == companyId && p.IsActive).AsNoTracking().Where(p => !taken.Any(i => i.ProductId == p.Id));
			if (Clean(search) is { } text)
			{
				var like = Like(text);
				products = products.Where(p => EF.Functions.ILike(p.Name, like, "\\") || EF.Functions.ILike(EF.Functions.Collate(p.Sku, "default"), like, "\\"));
			}
			return await (from p in products
						  join c in repository.GetQueryable<ProductCategory>().AsNoTracking() on p.CategoryId equals c.Id
						  orderby p.Name, p.Id
						  select new StockProductOptionDto { Id = p.Id, Name = p.Name, Sku = p.Sku, IsPhysical = c.IsPhysical }).Take(Options).ToListAsync(cancellationToken);
		}

		/// <summary>The catalog's vendor rule: a Contacts company of the type Vendor that the user can see.</summary>
		private IQueryable<Company> Vendors(int companyId, int userId)
		{
			var links = repository.GetQueryable<CompanyContact>(c => c.OwnerCompanyId == companyId && (c.OwnerUserId == null || c.OwnerUserId == userId));
			var vendors = repository.GetQueryable<CompanyInfo>(i => i.TypeId == CompanyType.Vendor);
			return repository.GetQueryable<Company>().AsNoTracking().Where(c => links.Any(l => l.ContactCompanyId == c.Id) && vendors.Any(v => v.CompanyId == c.Id));
		}

		public async Task<List<StockVendorOptionDto>> VendorsAsync(int companyId, int userId, string? search, CancellationToken cancellationToken)
		{
			var vendors = Vendors(companyId, userId);
			if (Clean(search) is { } text)
			{
				var like = Like(text);
				vendors = vendors.Where(c => EF.Functions.ILike(c.Name, like, "\\"));
			}
			return await vendors.OrderBy(c => c.Name).ThenBy(c => c.Id).Take(Options).Select(c => new StockVendorOptionDto { Id = c.Id, Name = c.Name }).ToListAsync(cancellationToken);
		}

		public Task<List<StockLocationDto>> LocationsAsync(int companyId, CancellationToken cancellationToken) =>
			repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId).AsNoTracking().OrderBy(l => l.Name).ThenBy(l => l.Id)
				.Select(l => new StockLocationDto { Id = l.Id, Name = l.Name }).ToListAsync(cancellationToken);

		public async Task<StockResult<StockLocationDto>> SaveLocationAsync(int companyId, int? id, SaveStockLocationDto request, CancellationToken cancellationToken)
		{
			var name = Clean(request.Name);
			if (name == null) return StockResult<StockLocationDto>.Field("Name", "Enter a name.");
			if (name.Length > StockLimits.LocationName) return StockResult<StockLocationDto>.Field("Name", $"At most {StockLimits.LocationName} characters.");

			return await StockTransactions.RunAsync<StockResult<StockLocationDto>>(repository, async () =>
			{
				await LockCompanyAsync(companyId, cancellationToken);
				StockLocation? location = null;
				if (id is { } wanted)
				{
					location = await repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId && l.Id == wanted).SingleOrDefaultAsync(cancellationToken);
					if (location == null) return (StockOutcome.StockLocationNotFound, false);
				}
				var lower = name.ToLower();
				if (await repository.GetQueryable<StockLocation>(l => l.CompanyId == companyId && l.Id != (id ?? 0) && l.Name.ToLower() == lower).AnyAsync(cancellationToken))
					return (StockResult<StockLocationDto>.Field("Name", "A location with this name exists.", StockOutcome.LocationNameTaken), false);
				if (location == null)
				{
					location = new StockLocation { CompanyId = companyId, Name = name, CreationDate = time.GetUtcNow().UtcDateTime };
					repository.Create(location);
				}
				else location.Name = name;
				await repository.SaveAsync(cancellationToken);
				return (new(StockOutcome.Done, new StockLocationDto { Id = location.Id, Name = location.Name }), true);
			}, cancellationToken);
		}

		public async Task<StockFleetAssetPageDto> FleetAssetsAsync(int companyId, int userId, string? search, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var assets = access.Vehicles(reach, repository.GetQueryable<CompanyAsset>(a => a.CompanyId == companyId && a.StatusId != AssetStatus.Sold)).AsNoTracking();
			if (Clean(search) is { } text)
			{
				var like = Like(text);
				assets = assets.Where(a => EF.Functions.ILike(EF.Functions.Collate(a.AssetCode, "default"), like, "\\") || (a.Make != null && EF.Functions.ILike(a.Make, like, "\\"))
					|| (a.Model != null && EF.Functions.ILike(a.Model, like, "\\")) || (a.Vin != null && EF.Functions.ILike(a.Vin, like, "\\")));
			}
			var total = await assets.CountAsync(cancellationToken);
			var rows = await (from a in assets
							  join u in repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId) on a.OrgUnitId equals (int?)u.Id into units
							  from u in units.DefaultIfEmpty()
							  orderby a.AssetCode, a.Id
							  select new StockFleetAssetDto
							  {
								  Id = a.Id, Code = a.AssetCode, Year = a.Year, Make = a.Make, Model = a.Model, TypeId = a.AssetTypeId, StatusId = a.StatusId,
								  OrgUnitName = u == null ? null : u.Name, Cost = a.AcquisitionCost,
							  }).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
			return new StockFleetAssetPageDto { Items = rows, Total = total };
		}
	}
}
