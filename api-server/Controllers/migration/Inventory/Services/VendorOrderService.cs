using System.Globalization;
using System.Text;
using api_server.BillingManagement;
using api_server.CompanySettings;
using api_server.OrgAssets;
using api_server.Training;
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
	/// <summary>The filters of the order list. <c>Branch</c> is a unit id or "none".</summary>
	public sealed record VendorOrderQuery(string? Search, short? Status, string? Branch, string? Show = null);

	public interface IVendorOrderService
	{
		Task<VendorOrderPageDto> ListAsync(int companyId, int userId, VendorOrderQuery query, int page, CancellationToken cancellationToken);
		Task<VendorOrderSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken);
		Task<byte[]> ExportAsync(int companyId, int userId, VendorOrderQuery query, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<StockResult<CreateVendorOrderResultDto>> CreateAsync(int companyId, int userId, CreateVendorOrderDto request, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> UpdateAsync(int companyId, int userId, int id, UpdateVendorOrderDto request, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> IssueAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> ReceiveAsync(int companyId, int userId, int id, ReceiveVendorOrderDto request, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> CloseShortAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> CancelAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken);
		Task<StockResult<VendorOrderDto>> ArchiveAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken);
		/// <summary>The company's own addresses, each as one line of text.</summary>
		Task<List<string>> ShipToAsync(int companyId, CancellationToken cancellationToken);
	}

	public sealed class VendorOrderService(IRepository repository, IStockService stock, IStockMovementService movements, IDocumentNumberService numbers,
		ICompanySettingsService settings, IOrgAssetsService orgAssets, api_server.OrgAccess.IOrgAccessService access, TimeProvider time) : IVendorOrderService
	{
		public const int PageSize = 50;
		private const string Source = "Purchase order";
		private static readonly string[] StatusNames = ["Pending", "Issued", "Received", "Archived", "Cancelled"];

		/// <summary>The orders of the caller's level, and always those the caller asked for.</summary>
		private IQueryable<VendorOrder> Orders(api_server.OrgAccess.OrgReach reach)
		{
			return Seen(reach, Orders(reach.CompanyId));
		}

		/// <summary>Orders of the reach's units, and always those the caller requested.</summary>
		private static IQueryable<VendorOrder> Seen(api_server.OrgAccess.OrgReach reach, IQueryable<VendorOrder> orders)
		{
			if (reach.UnitIds is not { } units) return orders;
			var me = reach.UserId;
			return orders.Where(o => o.RequestedByUserId == me || (o.OrgUnitId != null && units.Contains(o.OrgUnitId.Value)));
		}

		private IQueryable<VendorOrder> Orders(int companyId) => repository.GetQueryable<VendorOrder>(o => o.CompanyId == companyId).AsNoTracking();

		private static string Like(string value) => "%" + value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

		private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

		/// <summary>The orders the Open and Total Value figures count; the list filters by the same condition.</summary>
		private static IQueryable<VendorOrder> Shown(IQueryable<VendorOrder> orders, string? show) => show switch
		{
			"open" => orders.Where(o => o.StatusId == VendorOrderStatus.Pending || o.StatusId == VendorOrderStatus.Issued),
			"active" => orders.Where(o => o.StatusId != VendorOrderStatus.Archived && o.StatusId != VendorOrderStatus.Cancelled),
			_ => orders,
		};

		private IQueryable<VendorOrder> Filtered(api_server.OrgAccess.OrgReach reach, VendorOrderQuery query)
		{
			var orders = Shown(Orders(reach), query.Show);
			if (query.Status is { } status) orders = orders.Where(o => o.StatusId == status);
			if (query.Branch == "none") orders = orders.Where(o => o.OrgUnitId == null);
			else if (int.TryParse(query.Branch, NumberStyles.None, CultureInfo.InvariantCulture, out var branch)) orders = orders.Where(o => o.OrgUnitId == branch);
			if (Clean(query.Search) is { } search)
			{
				// The order's own columns have the database's default collation, which ILIKE works with.
				var like = Like(search);
				var lines = repository.GetQueryable<VendorOrderLine>();
				orders = orders.Where(o => EF.Functions.ILike(o.Number, like, "\\") || EF.Functions.ILike(o.VendorName, like, "\\") || EF.Functions.ILike(o.RequestedByName, like, "\\")
					|| lines.Any(l => l.OrderId == o.Id && (EF.Functions.ILike(l.Name, like, "\\") || EF.Functions.ILike(l.PartNumber, like, "\\"))));
			}
			return orders;
		}

		private static IQueryable<VendorOrder> Newest(IQueryable<VendorOrder> orders) => orders.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id);

		private async Task<List<VendorOrderRowDto>> RowsAsync(int companyId, IQueryable<VendorOrder> orders, CancellationToken cancellationToken)
		{
			var lines = repository.GetQueryable<VendorOrderLine>();
			var units = repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId);
			return await orders.Select(o => new VendorOrderRowDto
			{
				Id = o.Id, Number = o.Number, VendorName = o.VendorName, RequestedByName = o.RequestedByName, OrderDate = o.OrderDate, DeliveryDate = o.DeliveryDate,
				OrgUnitName = units.Where(u => u.Id == o.OrgUnitId).Select(u => u.Name).FirstOrDefault(),
				LineCount = lines.Count(l => l.OrderId == o.Id),
				Units = lines.Where(l => l.OrderId == o.Id).Sum(l => (long)l.Quantity),
				ReceivedUnits = lines.Where(l => l.OrderId == o.Id).Sum(l => (long)l.Received),
				Total = o.Total, StatusId = o.StatusId, ClosedShort = o.ClosedShort,
			}).ToListAsync(cancellationToken);
		}

		public async Task<VendorOrderPageDto> ListAsync(int companyId, int userId, VendorOrderQuery query, int page, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var orders = Filtered(reach, query);
			return new VendorOrderPageDto
			{
				Items = await RowsAsync(companyId, Newest(orders).Skip((page - 1) * PageSize).Take(PageSize), cancellationToken),
				Total = await orders.CountAsync(cancellationToken),
				All = await Orders(reach).CountAsync(cancellationToken),
			};
		}

		public async Task<VendorOrderSummaryDto> SummaryAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var orders = Orders(reach);
			return new VendorOrderSummaryDto
			{
				Total = await orders.CountAsync(cancellationToken),
				Open = await Shown(orders, "open").CountAsync(cancellationToken),
				Received = await orders.CountAsync(o => o.StatusId == VendorOrderStatus.Received, cancellationToken),
				TotalValue = await Shown(orders, "active").SumAsync(o => o.Total, cancellationToken),
			};
		}

		public async Task<byte[]> ExportAsync(int companyId, int userId, VendorOrderQuery query, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var rows = await RowsAsync(companyId, Newest(Filtered(reach, query)), cancellationToken);
			var csv = new StringBuilder("PO Number,Vendor,Requested By,Order Date,Requested Delivery,Branch,Lines,Units,Received Units,Total,Status\r\n");
			foreach (var r in rows)
			{
				csv.AppendJoin(',', new[]
				{
					r.Number, r.VendorName, r.RequestedByName, Day(r.OrderDate), r.DeliveryDate is { } delivery ? Day(delivery) : null, r.OrgUnitName,
					r.LineCount.ToString(CultureInfo.InvariantCulture), r.Units.ToString(CultureInfo.InvariantCulture), r.ReceivedUnits.ToString(CultureInfo.InvariantCulture),
					r.Total.ToString("0.00", CultureInfo.InvariantCulture), StatusNames[r.StatusId - 1] + (r.ClosedShort ? " (closed as short)" : ""),
				}.Select(StockService.CsvField)).Append("\r\n");
			}
			// With the byte order mark, so that a spreadsheet reads it as UTF-8.
			return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
		}

		private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

		public async Task<StockResult<VendorOrderDto>> GetAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			var order = await Orders(reach).Where(o => o.Id == id).SingleOrDefaultAsync(cancellationToken);
			if (order == null) return StockOutcome.OrderNotFound;
			var lines = await repository.GetQueryable<VendorOrderLine>(l => l.OrderId == id).AsNoTracking().OrderBy(l => l.Position).ThenBy(l => l.Id).ToListAsync(cancellationToken);
			var services = await ServicesAsync(companyId, lines.Select(l => l.ItemId).ToList(), cancellationToken);
			var receipts = await repository.GetQueryable<VendorOrderReceipt>(r => r.OrderId == id).AsNoTracking().OrderBy(r => r.Id).ToListAsync(cancellationToken);
			var receiptIds = receipts.Select(r => r.Id).ToList();
			var receiptLines = await repository.GetQueryable<VendorOrderReceiptLine>(l => receiptIds.Contains(l.ReceiptId)).AsNoTracking().ToListAsync(cancellationToken);
			var events = await repository.GetQueryable<VendorOrderEvent>(e => e.OrderId == id).AsNoTracking().OrderBy(e => e.Id).ToListAsync(cancellationToken);
			var userIds = events.Select(e => e.UserId).Concat(receipts.Select(r => r.UserId)).Distinct().ToList();
			var users = await repository.GetQueryable<User>(u => userIds.Contains(u.Id)).AsNoTracking()
				.Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName }).ToListAsync(cancellationToken);
			var names = users.ToDictionary(u => u.Id, u => TrainingMembers.NameOf(u.DisplayName, u.FirstName, u.LastName));
			var lineNames = lines.ToDictionary(l => l.Id, l => l.Name);
			var companyName = await repository.GetQueryable<Company>(c => c.Id == companyId).AsNoTracking().Select(c => c.Name).SingleAsync(cancellationToken);
			var branch = order.OrgUnitId == null ? null
				: await repository.GetQueryable<OrgUnit>(u => u.CompanyId == companyId && u.Id == order.OrgUnitId).AsNoTracking().Select(u => u.Name).SingleOrDefaultAsync(cancellationToken);
			return new(StockOutcome.Done, new VendorOrderDto
			{
				Id = order.Id, Number = order.Number, CompanyName = companyName, VendorCompanyId = order.VendorCompanyId, VendorName = order.VendorName,
				OrderDate = order.OrderDate, DeliveryDate = order.DeliveryDate, ShipTo = order.ShipTo,
				ShippingMethodId = order.ShippingMethodId, ShippingMethodName = order.ShippingMethodId is { } method ? VendorOrderShipping.Names[method - 1] : null,
				PaymentTermId = order.PaymentTermId, PaymentTermName = order.PaymentTermId is { } term ? VendorOrderTerms.Names[term - 1] : null,
				RequestedByUserId = order.RequestedByUserId, RequestedByName = order.RequestedByName, OrgUnitId = order.OrgUnitId, OrgUnitName = branch,
				Subtotal = order.Subtotal, ShippingCost = order.ShippingCost, TaxAmount = order.TaxAmount, Total = order.Total, Note = order.Note,
				StatusId = order.StatusId, ClosedShort = order.ClosedShort, Version = order.Version,
				Lines = lines.Select(l => new VendorOrderLineDto
				{
					Id = l.Id, ItemId = l.ItemId, Name = l.Name, PartNumber = l.PartNumber, Quantity = l.Quantity, UnitCost = l.UnitCost, BundlePrice = l.BundlePrice,
					BundleQuantity = l.BundleQuantity, MinOrder = l.MinOrder, UnitPrice = l.UnitPrice, Amount = l.Amount, Received = l.Received, Broken = l.Broken,
					Open = l.Quantity - l.Received, IsService = services.Contains(l.ItemId),
				}).ToList(),
				Receipts = receipts.Select(r => new VendorOrderReceiptDto
				{
					Id = r.Id, Date = r.Date, By = names.GetValueOrDefault(r.UserId), Note = r.Note,
					Lines = receiptLines.Where(l => l.ReceiptId == r.Id).OrderBy(l => l.LineId)
						.Select(l => new VendorOrderReceiptLineDto { LineId = l.LineId, Name = lineNames[l.LineId], Received = l.Received, Broken = l.Broken }).ToList(),
				}).ToList(),
				History = events.Select(e => new VendorOrderEventDto { TypeId = e.TypeId, Date = e.Date, By = names.GetValueOrDefault(e.UserId), Note = e.Note }).ToList(),
			});
		}

		/// <summary>Those of the items that are services now.</summary>
		private async Task<HashSet<int>> ServicesAsync(int companyId, List<int> ids, CancellationToken cancellationToken) =>
			(await repository.GetQueryable<StockItem>(i => i.CompanyId == companyId && ids.Contains(i.Id) && i.TypeId == StockItemType.Service).AsNoTracking()
				.Select(i => i.Id).ToListAsync(cancellationToken)).ToHashSet();

		/// <summary>What the request asks for after all checks, with the lines at their prices.</summary>
		private sealed record Draft(VendorOrder Values, List<VendorOrderLine> Lines);

		private static decimal PriceOf(VendorOrderLine line) =>
			line.BundlePrice is { } bundle && line.BundleQuantity > 0 && line.Quantity >= line.BundleQuantity ? bundle : line.UnitCost;

		/// <summary>
		/// Checks the request and prices it, inside the transaction. Locks the rows of the items. <paramref name="current"/> and its
		/// <paramref name="kept"/> lines: what may stay unchanged and keeps its copies.
		/// </summary>
		private async Task<(Draft? Draft, StockResult<VendorOrderDto>? Refusal)> ReadAsync(int companyId, int userId, CreateVendorOrderDto d, VendorOrder? current,
			List<VendorOrderLine> kept, CancellationToken cancellationToken)
		{
			var errors = new Dictionary<string, string[]>();
			void Bad(string field, string message) => errors.TryAdd(field, [message]);

			var vendorName = current?.VendorCompanyId == d.VendorCompanyId ? current.VendorName : await stock.VendorNameAsync(companyId, userId, d.VendorCompanyId, cancellationToken);
			if (vendorName == null) Bad("VendorCompanyId", "Choose a vendor from your contacts.");
			if (d.OrderDate == null) Bad("OrderDate", "Choose the order date.");
			else if (d.DeliveryDate < d.OrderDate) Bad("DeliveryDate", "On or after the order date.");
			var shipTo = Clean(d.ShipTo);
			if (shipTo?.Length > VendorOrderLimits.ShipTo) Bad("ShipTo", $"At most {VendorOrderLimits.ShipTo} characters.");
			var note = Clean(d.Note);
			if (note?.Length > VendorOrderLimits.Note) Bad("Note", $"At most {VendorOrderLimits.Note} characters.");
			if (d.ShippingMethodId is { } method && (method < 1 || method > VendorOrderShipping.Names.Length)) Bad("ShippingMethodId", "Choose a shipping method.");
			if (d.PaymentTermId is { } term && (term < 1 || term > VendorOrderTerms.Names.Length)) Bad("PaymentTermId", "Choose payment terms.");
			if (d.ShippingCost < 0 || d.ShippingCost > VendorOrderLimits.Total) Bad("ShippingCost", "Enter an amount of 0 or more.");
			if (d.TaxAmount < 0 || d.TaxAmount > VendorOrderLimits.Total) Bad("TaxAmount", "Enter an amount of 0 or more.");

			var requestedBy = d.RequestedByUserId ?? userId;
			var requestedByName = current?.RequestedByUserId == requestedBy ? current.RequestedByName : null;
			if (requestedByName == null)
			{
				var member = (await TrainingMembers.ListAsync(repository, companyId, cancellationToken)).FirstOrDefault(m => m.UserId == requestedBy);
				if (member == null || !await access.SeesPersonAsync(await access.ReachAsync(companyId, userId, cancellationToken), requestedBy, cancellationToken)) Bad("RequestedByUserId", "Choose an active member of your company.");
				else requestedByName = member.Name.Length > VendorOrderLimits.PersonName ? member.Name[..VendorOrderLimits.PersonName] : member.Name;
			}
			var reach = await access.ReachAsync(companyId, userId, cancellationToken);
			// The unit of an existing order that is not changed may stay.
			if (!reach.IsAll && (current == null || d.OrgUnitId != current.OrgUnitId) && !reach.SeesUnit(d.OrgUnitId)) Bad("OrgUnitId", "Choose a branch or department of your level.");
			// A branch that is not changed may stay, inactive or not.
			if (d.OrgUnitId is { } unit && unit != current?.OrgUnitId && await orgAssets.CheckBranchAsync(companyId, unit, true, cancellationToken) != BranchCheck.Ok)
				Bad("OrgUnitId", "Choose an active branch of your company.");

			var asked = d.Lines ?? [];
			var lines = new List<VendorOrderLine>();
			if (asked.Count is < 1 or > VendorOrderLimits.Lines) Bad("Lines", $"An order has 1 to {VendorOrderLimits.Lines} lines.");
			else if (asked.Any(l => l.Quantity is < 1 or > VendorOrderLimits.Quantity)) Bad("Lines", $"Enter a whole number from 1 to {VendorOrderLimits.Quantity:N0} on every line.");
			else if (asked.Select(l => l.ItemId).Distinct().Count() != asked.Count) Bad("Lines", "List every item once.");
			else
			{
				var ids = asked.Select(l => l.ItemId).ToList();
				// A line that the order has already may stay; a new one is an item of the caller's level.
				if (!await stock.SeesItemsAsync(companyId, userId, ids.Where(i => kept.All(l => l.ItemId != i)).ToList(), cancellationToken))
					Bad("Lines", "Every item must be one of your stock items that is not archived.");
				await CheckoutStock.LockItemsAsync(repository, companyId, ids, cancellationToken);
				var items = (await stock.OrderItemsAsync(companyId, userId, ids, null, cancellationToken)).ToDictionary(i => i.Id);
				foreach (var (ask, position) in asked.Select((l, i) => (l, i)))
				{
					if (!items.TryGetValue(ask.ItemId, out var item) || item.Archived) { Bad("Lines", "Every item must be one of your stock items that is not archived."); continue; }
					var old = kept.FirstOrDefault(l => l.ItemId == ask.ItemId);
					var line = new VendorOrderLine
					{
						ItemId = ask.ItemId, Position = position, Quantity = ask.Quantity,
						Name = old?.Name ?? item.Name, PartNumber = old?.PartNumber ?? item.PartNumber, UnitCost = old?.UnitCost ?? item.UnitCost,
						BundlePrice = old != null ? old.BundlePrice : item.BundlePrice, BundleQuantity = old?.BundleQuantity ?? item.BundleQuantity, MinOrder = old?.MinOrder ?? item.MinOrder,
					};
					if (line.Quantity < line.MinOrder) Bad("Lines", $"{line.Name}: at least {line.MinOrder:N0}, the minimum order.");
					line.UnitPrice = PriceOf(line);
					line.Amount = line.Quantity * line.UnitPrice;
					lines.Add(line);
				}
			}
			if (current != null && !reach.IsAll)
			{
				// The same rule on the values the save would leave: nothing is written that takes the order from the caller.
				var after = Orders(companyId).Where(o => o.Id == current.Id).Select(o => new VendorOrder { RequestedByUserId = requestedBy, OrgUnitId = d.OrgUnitId });
				if (!await Seen(reach, after).AnyAsync(cancellationToken)) Bad("RequestedByUserId", "Choose a person of your level, or leave this as it is.");
			}
			if (errors.Count > 0) return (null, new StockResult<VendorOrderDto>(StockOutcome.Invalid, Errors: errors));

			var shipping = Math.Round(d.ShippingCost, 2);
			var tax = Math.Round(d.TaxAmount, 2);
			var subtotal = lines.Sum(l => l.Amount);
			var total = subtotal + shipping + tax;
			if (total > VendorOrderLimits.Total) return (null, StockResult<VendorOrderDto>.Field("Lines", "The total is too large."));
			if (total != d.Total) return (null, new StockResult<VendorOrderDto>(StockOutcome.PricesChanged));

			var values = new VendorOrder
			{
				VendorCompanyId = d.VendorCompanyId, VendorName = vendorName!.Length > VendorOrderLimits.VendorName ? vendorName[..VendorOrderLimits.VendorName] : vendorName,
				OrderDate = d.OrderDate!.Value, DeliveryDate = d.DeliveryDate, ShipTo = shipTo,
				ShippingMethodId = d.ShippingMethodId, PaymentTermId = d.PaymentTermId, RequestedByUserId = requestedBy, RequestedByName = requestedByName!,
				OrgUnitId = d.OrgUnitId, Subtotal = subtotal, ShippingCost = shipping, TaxAmount = tax, Total = total, Note = note,
			};
			return (new Draft(values, lines), null);
		}

		private void Record(int orderId, short typeId, int userId, string? note = null, int? receiptId = null) =>
			repository.Create(new VendorOrderEvent { OrderId = orderId, TypeId = typeId, UserId = userId, Date = time.GetUtcNow().UtcDateTime, Note = note, ReceiptId = receiptId });

		public async Task<StockResult<CreateVendorOrderResultDto>> CreateAsync(int companyId, int userId, CreateVendorOrderDto request, CancellationToken cancellationToken)
		{
			var year = CompanyToday.In(await settings.GetTimeZoneIdAsync(companyId, cancellationToken), time.GetUtcNow(), out _).Year;
			return await StockTransactions.RunAsync<StockResult<CreateVendorOrderResultDto>>(repository, async () =>
			{
				var (draft, refusal) = await ReadAsync(companyId, userId, request, null, [], cancellationToken);
				if (draft == null) return (new StockResult<CreateVendorOrderResultDto>(refusal!.Outcome, Errors: refusal.Errors, Message: refusal.Message), false);
				var order = draft.Values;
				order.CompanyId = companyId;
				order.Number = await numbers.NextAsync(companyId, BillingDocumentType.PurchaseOrder, year, cancellationToken);
				order.StatusId = request.Issue ? VendorOrderStatus.Issued : VendorOrderStatus.Pending;
				order.CreatedByUserId = userId;
				order.CreationDate = time.GetUtcNow().UtcDateTime;
				repository.Create(order);
				await repository.SaveAsync(cancellationToken);
				foreach (var line in draft.Lines)
				{
					line.OrderId = order.Id;
					repository.Create(line);
				}
				Record(order.Id, VendorOrderEventType.Created, userId);
				await repository.SaveAsync(cancellationToken);
				if (request.Issue)
				{
					Record(order.Id, VendorOrderEventType.Issued, userId);
					await repository.SaveAsync(cancellationToken);
				}
				return (new StockResult<CreateVendorOrderResultDto>(StockOutcome.Done, new CreateVendorOrderResultDto { Id = order.Id, Number = order.Number }), true);
			}, cancellationToken);
		}

		/// <summary>
		/// One step on an order: its row is locked first, then the version and the status are checked, the step runs and the version is raised.
		/// </summary>
		private async Task<StockResult<VendorOrderDto>> StepAsync(int companyId, int userId, int id, int version, short[] from, Func<VendorOrder, Task<StockResult<VendorOrderDto>?>> step,
			CancellationToken cancellationToken)
		{
			var result = await StockTransactions.RunAsync<StockResult<VendorOrderDto>>(repository, async () =>
			{
				await repository.DbContext.Database.SqlQuery<int>($"""
					SELECT "Id" AS "Value" FROM stock_vendor_order WHERE "Id" = {id} AND "CompanyId" = {companyId} FOR UPDATE
					""").ToListAsync(cancellationToken);
				var order = await repository.GetQueryable<VendorOrder>(o => o.Id == id && o.CompanyId == companyId).SingleOrDefaultAsync(cancellationToken);
				if (order == null || !await Orders(await access.ReachAsync(companyId, userId, cancellationToken)).AnyAsync(o => o.Id == id, cancellationToken)) return (StockOutcome.OrderNotFound, false);
				if (order.Version != version) return (StockOutcome.OrderChanged, false);
				if (!from.Contains(order.StatusId)) return (WrongStatus(order.StatusId), false);
				if (await step(order) is { } refusal) return (refusal, false);
				order.Version++;
				await repository.SaveAsync(cancellationToken);
				return (StockOutcome.Done, true);
			}, cancellationToken);
			return result.Outcome == StockOutcome.Done ? await GetAsync(companyId, userId, id, cancellationToken) : result;
		}

		private static StockResult<VendorOrderDto> WrongStatus(short statusId, string? hint = null) =>
			new(StockOutcome.OrderStatus, Message: $"This order is {StatusNames[statusId - 1].ToLowerInvariant()}. {hint ?? "That step is not possible."}");

		public Task<StockResult<VendorOrderDto>> UpdateAsync(int companyId, int userId, int id, UpdateVendorOrderDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, [VendorOrderStatus.Pending], async order =>
			{
				var kept = await repository.GetQueryable<VendorOrderLine>(l => l.OrderId == id).AsNoTracking().ToListAsync(cancellationToken);
				var (draft, refusal) = await ReadAsync(companyId, userId, request, order, kept, cancellationToken);
				if (draft == null) return refusal;
				var values = draft.Values;
				order.VendorCompanyId = values.VendorCompanyId;
				order.VendorName = values.VendorName;
				order.OrderDate = values.OrderDate;
				order.DeliveryDate = values.DeliveryDate;
				order.ShipTo = values.ShipTo;
				order.ShippingMethodId = values.ShippingMethodId;
				order.PaymentTermId = values.PaymentTermId;
				order.RequestedByUserId = values.RequestedByUserId;
				order.RequestedByName = values.RequestedByName;
				order.OrgUnitId = values.OrgUnitId;
				order.Subtotal = values.Subtotal;
				order.ShippingCost = values.ShippingCost;
				order.TaxAmount = values.TaxAmount;
				order.Total = values.Total;
				order.Note = values.Note;
				// A pending order has no receipts, so its lines can be written anew.
				await repository.DbContext.Set<VendorOrderLine>().Where(l => l.OrderId == id).ExecuteDeleteAsync(cancellationToken);
				foreach (var line in draft.Lines)
				{
					line.OrderId = id;
					repository.Create(line);
				}
				Record(id, VendorOrderEventType.Edited, userId);
				return null;
			}, cancellationToken);

		public Task<StockResult<VendorOrderDto>> IssueAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, [VendorOrderStatus.Pending], async order =>
			{
				var ids = await repository.GetQueryable<VendorOrderLine>(l => l.OrderId == id).AsNoTracking().Select(l => l.ItemId).ToListAsync(cancellationToken);
				await CheckoutStock.LockItemsAsync(repository, companyId, ids, cancellationToken);
				var archived = (await stock.OrderItemsAsync(companyId, userId, ids, null, cancellationToken)).FirstOrDefault(i => i.Archived);
				if (archived != null) return new(StockOutcome.ItemArchived, Message: $"{archived.Name} is archived. Remove it from the order first.");
				order.StatusId = VendorOrderStatus.Issued;
				Record(id, VendorOrderEventType.Issued, userId);
				return null;
			}, cancellationToken);

		public Task<StockResult<VendorOrderDto>> ReceiveAsync(int companyId, int userId, int id, ReceiveVendorOrderDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, [VendorOrderStatus.Issued], async order =>
			{
				var note = Clean(request.Note);
				if (note?.Length > VendorOrderLimits.StepNote) return StockResult<VendorOrderDto>.Field("Note", $"At most {VendorOrderLimits.StepNote} characters.");
				var lines = await repository.GetQueryable<VendorOrderLine>(l => l.OrderId == id).ToListAsync(cancellationToken);
				var asked = request.Lines ?? [];
				if (asked.Select(l => l.LineId).Distinct().Count() != asked.Count || asked.Any(a => lines.All(l => l.Id != a.LineId)))
					return StockResult<VendorOrderDto>.Field("Lines", "These lines are not the lines of the order.");
				foreach (var a in asked)
				{
					var line = lines.Single(l => l.Id == a.LineId);
					if (a.Received < 0 || a.Received > line.Quantity - line.Received)
						return StockResult<VendorOrderDto>.Field("Lines", $"{line.Name}: from 0 to {line.Quantity - line.Received:N0} are still to arrive.");
					if (a.Broken < 0 || a.Broken > a.Received) return StockResult<VendorOrderDto>.Field("Lines", $"{line.Name}: broken is from 0 to what was received.");
				}
				var arrived = asked.Where(a => a.Received > 0).ToList();
				if (arrived.Count == 0) return StockResult<VendorOrderDto>.Field("Lines", "Enter what was received.");

				var receipt = new VendorOrderReceipt { OrderId = id, UserId = userId, Date = time.GetUtcNow().UtcDateTime, Note = note };
				repository.Create(receipt);
				await repository.SaveAsync(cancellationToken);
				var moves = new List<StockMove>();
				// Locked in the movement's order before anything that refers to the items is written.
				var itemIds = arrived.Select(a => lines.Single(l => l.Id == a.LineId).ItemId).ToList();
				await CheckoutStock.LockItemsAsync(repository, companyId, itemIds, cancellationToken);
				var services = await ServicesAsync(companyId, itemIds, cancellationToken);
				foreach (var a in arrived)
				{
					var line = lines.Single(l => l.Id == a.LineId);
					line.Received += a.Received;
					line.Broken += a.Broken;
					repository.Create(new VendorOrderReceiptLine { ReceiptId = receipt.Id, LineId = line.Id, Received = a.Received, Broken = a.Broken });
					var good = a.Received - a.Broken;
					if (good > 0 && !services.Contains(line.ItemId)) moves.Add(new StockMove(line.ItemId, good, StockMovementType.Order, Source, order.Number));
				}
				if (moves.Count > 0)
				{
					var moved = await movements.MoveAsync(companyId, userId, moves, cancellationToken);
					var name = lines.FirstOrDefault(l => l.ItemId == moved.ItemId)?.Name ?? "an item";
					if (moved.Outcome == StockOutcome.Invalid) return new(StockOutcome.ItemNotAdjustable, Message: $"{name} holds at most {StockLimits.Quantity:N0} units.");
					if (moved.Outcome != StockOutcome.Done) return new(moved.Outcome, Message: $"{name} cannot take stock: it is archived.");
				}
				if (lines.All(l => l.Received == l.Quantity)) order.StatusId = VendorOrderStatus.Received;
				Record(id, VendorOrderEventType.Received, userId, note, receipt.Id);
				return null;
			}, cancellationToken);

		public Task<StockResult<VendorOrderDto>> CloseShortAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, [VendorOrderStatus.Issued], async order =>
			{
				var note = Clean(request.Note);
				if (note?.Length > VendorOrderLimits.StepNote) return StockResult<VendorOrderDto>.Field("Note", $"At most {VendorOrderLimits.StepNote} characters.");
				if (!await repository.GetQueryable<VendorOrderLine>(l => l.OrderId == id && l.Received > 0).AnyAsync(cancellationToken))
					return WrongStatus(order.StatusId, "Nothing has been received: cancel it instead.");
				order.StatusId = VendorOrderStatus.Received;
				order.ClosedShort = true;
				Record(id, VendorOrderEventType.ClosedShort, userId, note);
				return null;
			}, cancellationToken);

		public Task<StockResult<VendorOrderDto>> CancelAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, [VendorOrderStatus.Pending, VendorOrderStatus.Issued], async order =>
			{
				var reason = Clean(request.Note);
				if (reason == null || reason.Length > VendorOrderLimits.StepNote) return StockResult<VendorOrderDto>.Field("Note", $"Enter a reason of 1 to {VendorOrderLimits.StepNote} characters.");
				if (await repository.GetQueryable<VendorOrderLine>(l => l.OrderId == id && l.Received > 0).AnyAsync(cancellationToken))
					return WrongStatus(order.StatusId, "Something has been received: close it as short instead.");
				order.StatusId = VendorOrderStatus.Cancelled;
				Record(id, VendorOrderEventType.Cancelled, userId, reason);
				return null;
			}, cancellationToken);

		public Task<StockResult<VendorOrderDto>> ArchiveAsync(int companyId, int userId, int id, VendorOrderStepDto request, CancellationToken cancellationToken) =>
			StepAsync(companyId, userId, id, request.Version, [VendorOrderStatus.Received], order =>
			{
				order.StatusId = VendorOrderStatus.Archived;
				Record(id, VendorOrderEventType.Archived, userId);
				return Task.FromResult<StockResult<VendorOrderDto>?>(null);
			}, cancellationToken);

		public async Task<List<string>> ShipToAsync(int companyId, CancellationToken cancellationToken)
		{
			var locations = await repository.GetQueryable<CompanyLocation>(l => l.CompanyId == companyId).AsNoTracking().OrderBy(l => l.Name).ThenBy(l => l.Id)
				.Select(l => new { l.Name, l.Street, l.City, l.State, l.Zip }).ToListAsync(cancellationToken);
			return locations.Select(l =>
			{
				var address = string.Join(", ", new[] { Clean(l.Street), Clean(l.City), Clean($"{l.State} {l.Zip}") }.Where(part => part != null));
				var text = Clean(l.Name) is { } name && address.Length > 0 ? $"{name} · {address}" : Clean(l.Name) ?? address;
				return text.Length > VendorOrderLimits.ShipTo ? text[..VendorOrderLimits.ShipTo] : text;
			}).Where(text => text.Length > 0).Distinct().ToList();
		}
	}
}
