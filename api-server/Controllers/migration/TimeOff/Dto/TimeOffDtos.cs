using System.ComponentModel.DataAnnotations;
using api_server.FleetManagement;
using db_model.TimeOff;

namespace api_server.TimeOff
{
	public class TimeOffRowDto
	{
		public int Id { get; set; }
		/// <summary>Shown as TO-1001.</summary>
		public int Number { get; set; }
		public string? PersonName { get; set; }
		public short TypeId { get; set; }
		public string? OtherType { get; set; }
		public DateOnly StartDate { get; set; }
		public DateOnly EndDate { get; set; }
		/// <summary>Both ends included.</summary>
		public int Days { get; set; }
		/// <summary>By the company's date: 1 past, 2 current, 3 upcoming.</summary>
		public short WhenId { get; set; }
		public short StatusId { get; set; }
		public string? ApproverName { get; set; }
		public DateTime? DecidedDate { get; set; }
		public string? Note { get; set; }
		public string? Reason { get; set; }
		public DateTime CreationDate { get; set; }
		public bool CanDecide { get; set; }
		public bool CanCancel { get; set; }
	}

	public class TimeOffPageDto
	{
		public required List<TimeOffRowDto> Items { get; set; }
		public int TotalMatching { get; set; }
	}

	/// <summary>The caller's own figures.</summary>
	public class TimeOffMineDto
	{
		public int Pending { get; set; }
		public int UpcomingApproved { get; set; }
		/// <summary>Approved days from January 1 to today, both included.</summary>
		public int DaysThisYear { get; set; }
		public int Denied { get; set; }
	}

	public class TimeOffTeamDto
	{
		/// <summary>Pending requests of other people.</summary>
		public int AwaitingApproval { get; set; }
		public int OutToday { get; set; }
		public int UpcomingApproved { get; set; }
		public int Requests { get; set; }
	}

	public class TimeOffSummaryDto
	{
		/// <summary>The company's date.</summary>
		public DateOnly Today { get; set; }
		public required TimeOffMineDto Mine { get; set; }
		public required TimeOffTeamDto Team { get; set; }
	}

	public class TimeOffCreateDto : IValidatableObject
	{
		public short? TypeId { get; set; }
		/// <summary>Required for the type Other, refused for the others.</summary>
		public string? OtherType { get; set; }
		public DateOnly? StartDate { get; set; }
		public DateOnly? EndDate { get; set; }
		public string? Reason { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (TypeId is not { } type || type < 1 || type > TimeOffType.Max) yield return new("Choose a type of time off.", [nameof(TypeId)]);
			var other = WorkOrderRules.Text(OtherType);
			if (TypeId == TimeOffType.Other && other == null) yield return new("Describe the type of time off.", [nameof(OtherType)]);
			else if (TypeId != TimeOffType.Other && other != null) yield return new("Only the type Other takes a description.", [nameof(OtherType)]);
			else if (other?.Length > TimeOffLimits.OtherType) yield return new($"Use at most {TimeOffLimits.OtherType} characters.", [nameof(OtherType)]);
			if (StartDate == null) yield return new("Enter the first day.", [nameof(StartDate)]);
			if (EndDate == null) yield return new("Enter the last day.", [nameof(EndDate)]);
			else if (EndDate < StartDate) yield return new("The last day cannot be before the first.", [nameof(EndDate)]);
			if (WorkOrderRules.Text(Reason)?.Length > TimeOffLimits.Reason) yield return new($"Use at most {TimeOffLimits.Reason} characters.", [nameof(Reason)]);
		}
	}

	public class TimeOffDecisionDto : IValidatableObject
	{
		/// <summary>Required to deny.</summary>
		public string? Note { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (WorkOrderRules.Text(Note)?.Length > TimeOffLimits.Note) yield return new($"Use at most {TimeOffLimits.Note} characters.", [nameof(Note)]);
		}
	}
}
