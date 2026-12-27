namespace db_model.FleetManagement
{
	// Display choices of a maintenance order. Short ids with check constraints and no ref tables (as geofences): the names live in the portal and, for import and search, in the service.

	public static class WorkOrderStatus
	{
		public const short Draft = 1;
		public const short Approved = 2;
		public const short InProgress = 3;
		public const short OnHold = 4;
		public const short Completed = 5;
		public const short Archived = 6;
		public const short Max = Archived;

		/// <summary>"Open" means not Completed and not Archived.</summary>
		public static bool IsClosed(short statusId) => statusId is Completed or Archived;
	}

	public static class WorkOrderPriority
	{
		public const short Low = 1;
		public const short Medium = 2;
		public const short High = 3;
		public const short Critical = 4;
		public const short Max = Critical;
	}

	public static class WorkOrderSource
	{
		public const short OperatorComplaint = 1;
		public const short DriverInspection = 2;
		public const short PreventiveMaintenance = 3;
		public const short PredictiveAlert = 4;
		public const short Diagnostic = 5;
		public const short Telematics = 6;
		public const short WalkAround = 7;
		public const short ScheduledJob = 8;
		public const short Other = 9;
		public const short CsvImport = 10;
		public const short Max = CsvImport;
	}

	/// <summary>1 Brakes, 2 Engine, 3 Transmission, 4 Electrical, 5 HVAC, 6 Tires, 7 Suspension, 8 Body, 9 Fluids, 10 Hydraulics, 11 Safety Equipment, 12 Other.</summary>
	public static class WorkOrderCategory
	{
		public const short Max = 12;
	}

	/// <summary>1 Preventive Maintenance, 2 Corrective Repair, 3 Emergency, 4 Safety Inspection, 5 State Inspection, 6 Warranty, 7 Other.</summary>
	public static class WorkOrderRepairType
	{
		public const short PreventiveMaintenance = 1;
		public const short Max = 7;
	}

	/// <summary>1 In-Shop, 2 On-Site, 3 Roadside, 4 Vendor / Outsourced, 5 Customer Site.</summary>
	public static class WorkOrderServiceLocation
	{
		public const short InShop = 1;
		public const short Vendor = 4;
		public const short Max = 5;
	}

	/// <summary>1 Check Engine Light, 2 Strange noise, 3 Vibration, 4 Fluid leak, 5 Smoke / smell, 6 Hard start, 7 Overheating, 8 Low power, 9 Brake feel, 10 Steering pull, 11 Tire wear.</summary>
	public static class WorkOrderSymptom
	{
		public const short Max = 11;
	}

	public static class WorkOrderLimits
	{
		public const int Title = 200;
		public const int Vendor = 200;
		public const int PoNumber = 50;
		public const int Description = 4000;
		public const int DtcCodes = 500;
		public const int CompletionNotes = 4000;
		/// <summary>Extra characters accepted before trimming.</summary>
		public const int RawSlack = 100;
		public const decimal MaxHours = 9999.99m;
		public const decimal MaxMoney = 9999999.99m;
		public const double MaxMeter = 1e10;
		public const int MinYear = 2000;
		public const int MaxYear = 2100;
		public const int FirstNumber = 1001;
		public const int ImportRows = 1000;
		public const int PageSize = 500;
		public const int AssetOrders = 50;
		public const int PhotoName = 200;
		public const int PhotoFileName = 50;
		public const int Photos = 20;
		public const long PhotoBytes = 10 * 1024 * 1024;
		public const long PhotoPixels = 50_000_000;
		public const int PhotoLongSide = 2560;
	}
}
