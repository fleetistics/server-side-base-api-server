using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>What completing and reopening an order does to the last service of a schedule. Pure: no database.</summary>
	public static class ServiceCompletion
	{
		/// <summary>Sets the last service to the completion and keeps the values before it in the link.</summary>
		/// <param name="odometerMeters">The order's reading, else the asset's; null without both.</param>
		/// <param name="engineSeconds">As <paramref name="odometerMeters"/>.</param>
		public static void Apply(FleetServiceSchedule schedule, FleetWorkOrderService link, DateOnly completed, double? odometerMeters, double? engineSeconds)
		{
			link.DateBefore = schedule.LastServiceDate;
			link.MetersBefore = schedule.LastServiceMeters;
			link.EngineSecondsBefore = schedule.LastServiceEngineSeconds;
			link.OdometerKeptBefore = schedule.OdometerKept;
			link.EngineKeptBefore = schedule.EngineKept;

			schedule.LastServiceDate = completed;
			if (odometerMeters != null)
			{
				schedule.LastServiceMeters = odometerMeters;
				schedule.OdometerKept = false;
			}
			else if (schedule.DistanceIntervalMeters != null) schedule.OdometerKept = true;
			if (engineSeconds != null)
			{
				schedule.LastServiceEngineSeconds = engineSeconds;
				schedule.EngineKept = false;
			}
			else if (schedule.EngineIntervalSeconds != null) schedule.EngineKept = true;

			link.AppliedRevision = ++schedule.Revision;
		}

		/// <summary>Puts the values before back, unless the schedule has been edited or serviced since.</summary>
		public static void Undo(FleetServiceSchedule schedule, FleetWorkOrderService link)
		{
			if (link.AppliedRevision == null) return;
			if (schedule.Revision == link.AppliedRevision)
			{
				schedule.LastServiceDate = link.DateBefore;
				schedule.LastServiceMeters = link.MetersBefore;
				schedule.LastServiceEngineSeconds = link.EngineSecondsBefore;
				schedule.OdometerKept = link.OdometerKeptBefore;
				schedule.EngineKept = link.EngineKeptBefore;
			}
			schedule.Revision++;
			link.AppliedRevision = null;
		}
	}
}
