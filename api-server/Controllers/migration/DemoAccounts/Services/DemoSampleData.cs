using api_server.Assets;
using api_server.Controllers.Contacts.Dto;
using api_server.Controllers.Contacts.Services;
using api_server.FleetManagement;
using api_server.Inventory;
using api_server.Jobs;
using db_model.Assets;
using db_model.DemoAccounts;
using db_model.FleetManagement;
using db_model.Inventory;
using exs.Database.Commons.Interfaces;

namespace api_server.DemoAccounts
{
	/// <summary>A step of the sample data was not accepted. The message names the step and the outcome, never an entry.</summary>
	public sealed class DemoStepException(string step, string outcome) : Exception($"{step}: {outcome}");

	/// <summary>
	/// The sample data of a new demo, made with the portal's own services so that it obeys their rules: vehicles, customers with an invented person each, stock,
	/// work orders and jobs. Recognisable as invented: DEMO codes, 555 numbers and example.com addresses; no device and no driver.
	/// </summary>
	public sealed class DemoSampleData(IRepository repository, IAssetsService assets, IContactsService contacts, IStockService stock, IWorkOrdersService workOrders, IJobService jobs)
	{
		private const string Note = "Sample data";
		private const int WorkOrderCount = 8;
		private const int JobCount = 10;

		private static readonly string[] FirstNames = ["Alex", "Jordan", "Taylor", "Morgan", "Casey", "Riley", "Jamie", "Avery", "Parker", "Quinn", "Reese", "Rowan", "Skyler", "Drew", "Emerson", "Finley", "Harper", "Kendall", "Logan", "Sawyer"];
		private static readonly string[] LastNames = ["Sample", "Demo", "Placeholder", "Example", "Testerman", "Mockley", "Fillmore", "Specimen", "Model", "Draft"];

		/// <summary>Name, unit cost, quantity and reorder point; some are below it.</summary>
		private static readonly (string Name, decimal Cost, int Quantity, int Reorder)[] Stock =
		[
			("Engine oil 15W-40, 1 gal", 18.50m, 42, 12), ("Oil filter", 9.25m, 4, 10), ("Air filter", 21.00m, 16, 6), ("Wiper blade set", 14.75m, 3, 8),
			("Brake pad set", 68.00m, 11, 4), ("Coolant, 1 gal", 13.40m, 25, 8), ("Hydraulic hose", 37.90m, 2, 5), ("Safety vest", 7.60m, 60, 20),
			("Nitrile gloves, box", 11.20m, 5, 15), ("LED work light", 46.00m, 9, 3),
		];

		public async Task CreateAsync(DemoAccount demo, DemoProfile profile, int userId, DateOnly today, CancellationToken cancellationToken)
		{
			var vehicleIds = await AssetsAsync(demo, profile, userId, today, cancellationToken);
			await CustomersAsync(demo, profile, userId, cancellationToken);
			await StockAsync(demo.CompanyId, userId, cancellationToken);
			await WorkOrdersAsync(demo, vehicleIds, userId, today, cancellationToken);
			await JobsAsync(demo, userId, today, cancellationToken);
		}

		private async Task<List<int>> AssetsAsync(DemoAccount demo, DemoProfile profile, int userId, DateOnly today, CancellationToken cancellationToken)
		{
			var names = new[] { profile.Truck, profile.Van, profile.Pickup };
			var vehicleIds = new List<int>();
			for (var i = 0; i < demo.FleetSize; i++)
			{
				var status = i % 7 == 6 ? AssetStatus.OutOfService : i % 5 == 3 ? AssetStatus.InShop : AssetStatus.Active;
				var name = names[i % names.Length].Split(' ', 2);
				vehicleIds.Add(await AssetAsync(demo.CompanyId, userId, new AssetCreateDto
				{
					AssetCode = $"DEMO-{i + 1:D3}", AssetTypeId = AssetType.Vehicle, StatusId = status, Year = (short)(today.Year - 1 - i % 6),
					Make = name[0], Model = name.Length > 1 ? name[1] : null, Notes = Note,
				}, cancellationToken));
			}
			(short Type, short Status, string Make, string Model)[] others =
			[
				(AssetType.Trailer, AssetStatus.Active, "Big Tex", "Utility Trailer"), (AssetType.Equipment, AssetStatus.Active, "Honda", "Generator"),
				(AssetType.Equipment, AssetStatus.InStorage, "Wacker Neuson", "Plate Compactor"),
			];
			for (var i = 0; i < others.Length; i++)
			{
				await AssetAsync(demo.CompanyId, userId, new AssetCreateDto
				{
					AssetCode = $"DEMO-{demo.FleetSize + i + 1:D3}", AssetTypeId = others[i].Type, StatusId = others[i].Status, Make = others[i].Make, Model = others[i].Model, Notes = Note,
				}, cancellationToken);
			}
			return vehicleIds;
		}

		private async Task<int> AssetAsync(int companyId, int userId, AssetCreateDto request, CancellationToken cancellationToken)
		{
			var result = await assets.CreateAsync(companyId, userId, request, cancellationToken);
			if (result.Outcome != AssetOutcome.Done) throw new DemoStepException("Asset", result.Outcome.ToString());
			return result.Value!.Id;
		}

		private async Task CustomersAsync(DemoAccount demo, DemoProfile profile, int userId, CancellationToken cancellationToken)
		{
			for (var i = 0; i < demo.Customers.Count; i++)
			{
				var first = FirstNames[i % FirstNames.Length];
				var last = LastNames[i % LastNames.Length];
				var result = await contacts.CreateCompanyAsync(demo.CompanyId, userId, new SaveContactCompanyDto
				{
					Name = demo.Customers[i],
					Industry = profile.Label,
					PrimaryContact = new SaveContactPersonDto
					{
						FirstName = first, LastName = last, Email = $"{first}.{last}.{i + 1}@example.com".ToLowerInvariant(), Phone = $"(555) 010-{100 + i:D4}",
					},
				}, cancellationToken);
				if (result.Outcome != ContactOutcome.Done) throw new DemoStepException("Customer", result.Outcome.ToString());
			}
		}

		private async Task StockAsync(int companyId, int userId, CancellationToken cancellationToken)
		{
			for (var i = 0; i < Stock.Length; i++)
			{
				var (name, cost, quantity, reorder) = Stock[i];
				var result = await stock.CreateAsync(companyId, userId, new CreateStockItemDto
				{
					Name = name, Description = Note, PartNumber = $"DEMO-P{i + 1:D2}", TypeId = StockItemType.Product, UnitCost = cost, Quantity = quantity,
					ReorderPoint = reorder, MinOrder = 1, BundleQuantity = 1, StatusId = StockItemStatus.InStock, StateId = StockItemState.Operational,
				}, cancellationToken);
				if (result.Outcome != StockOutcome.Done) throw new DemoStepException("Stock", result.Outcome.ToString());
			}
		}

		private async Task WorkOrdersAsync(DemoAccount demo, List<int> vehicleIds, int userId, DateOnly today, CancellationToken cancellationToken)
		{
			(string Title, short Status, short Priority, int Due)[] orders =
			[
				("Preventive maintenance service", WorkOrderStatus.Approved, WorkOrderPriority.Medium, 3), ("Replace brake pads", WorkOrderStatus.InProgress, WorkOrderPriority.High, 1),
				("Tire rotation and inspection", WorkOrderStatus.Draft, WorkOrderPriority.Low, 12), ("Check engine light diagnosis", WorkOrderStatus.InProgress, WorkOrderPriority.Critical, -2),
				("Windshield replacement", WorkOrderStatus.OnHold, WorkOrderPriority.Medium, 6), ("Oil and filter change", WorkOrderStatus.Completed, WorkOrderPriority.Medium, -9),
				("Lift gate repair", WorkOrderStatus.Approved, WorkOrderPriority.High, -1), ("Annual safety inspection", WorkOrderStatus.Draft, WorkOrderPriority.Medium, 20),
			];
			await StockTransactions.RunAsync<bool>(repository, async () =>
			{
				for (var i = 0; i < WorkOrderCount; i++)
				{
					var order = orders[i % orders.Length];
					var (outcome, _) = await workOrders.CreateInTransactionAsync(demo.CompanyId, userId, new WorkOrderCreateDto
					{
						AssetId = vehicleIds[i % vehicleIds.Count], Title = order.Title, StatusId = order.Status, PriorityId = order.Priority,
						DueDate = today.AddDays(order.Due), Description = Note,
					}, cancellationToken);
					if (outcome != WorkOrderOutcome.Done) throw new DemoStepException("Work order", outcome.ToString());
				}
				await repository.SaveAsync(cancellationToken);
				return (true, true);
			}, cancellationToken);
		}

		private async Task JobsAsync(DemoAccount demo, int userId, DateOnly today, CancellationToken cancellationToken)
		{
			int[] days = [-5, -2, -1, 0, 0, 1, 2, 3, 5, 8];
			await StockTransactions.RunAsync<bool>(repository, async () =>
			{
				for (var i = 0; i < JobCount; i++)
				{
					var customer = demo.Customers[i % demo.Customers.Count];
					var result = await jobs.CreateTaskInTransactionAsync(demo.CompanyId, userId, new CompanyTaskDraft(
						$"{demo.Services[i % demo.Services.Count]} — {customer}", customer, Note, today.AddDays(days[i % days.Length]), new TimeOnly(8 + i % 8, 0), null, Note,
						Unassigned: true), cancellationToken);
					if (result.Outcome != JobOutcome.Done) throw new DemoStepException("Job", result.Outcome.ToString());
				}
				return (true, true);
			}, cancellationToken);
		}
	}
}
