using System.ComponentModel.DataAnnotations;
using api_server.FleetManagement;
using db_model.Kiosk;
using db_model.TimeOff;

namespace api_server.Kiosk
{
	public class KioskPersonDto
	{
		public int UserId { get; set; }
		public string? Name { get; set; }
		/// <summary>The person's main organization unit.</summary>
		public string? Department { get; set; }
	}

	public class KioskPersonDetailDto : KioskPersonDto
	{
		/// <summary>The last clock in, clock out, break or personal; null without one. Time off does not count.</summary>
		public short? LastActionId { get; set; }
		public DateTime? LastActionDate { get; set; }
	}

	/// <summary>What a device sends with an entry or a guest.</summary>
	public abstract class KioskCaptureDto
	{
		/// <summary>Made once for one tap and sent again when it is retried.</summary>
		public Guid RequestKey { get; set; }
		/// <summary>The picture, at most 1 MB. Without one a reason is given.</summary>
		public byte[]? Photo { get; set; }
		/// <summary>1 no camera, 2 access refused.</summary>
		public short? NoPhotoReasonId { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public double? AccuracyMeters { get; set; }

		protected IEnumerable<ValidationResult> ValidateCapture()
		{
			if (RequestKey == Guid.Empty) yield return new("The request key is missing.", [nameof(RequestKey)]);
			var photo = Photo is { Length: > 0 };
			if (photo && Photo!.Length > KioskLimits.PhotoBytes) yield return new("The picture can be at most 1 MB.", [nameof(Photo)]);
			if (photo == (NoPhotoReasonId != null)) yield return new("Send a picture, or say why there is none.", [nameof(Photo)]);
			else if (NoPhotoReasonId is { } reason && reason is not (KioskNoPhoto.NoCamera or KioskNoPhoto.AccessRefused))
				yield return new("Unknown reason.", [nameof(NoPhotoReasonId)]);
			if ((Latitude == null) != (Longitude == null)) yield return new("Send both latitude and longitude, or neither.", [nameof(Latitude)]);
			if (Latitude is < -90 or > 90) yield return new("The latitude is out of range.", [nameof(Latitude)]);
			if (Longitude is < -180 or > 180) yield return new("The longitude is out of range.", [nameof(Longitude)]);
			if (AccuracyMeters < 0) yield return new("The accuracy cannot be negative.", [nameof(AccuracyMeters)]);
		}
	}

	public class KioskEntryCreateDto : KioskCaptureDto, IValidatableObject
	{
		public int UserId { get; set; }
		/// <summary>1 clock in, 2 clock out, 3 break, 4 personal, 5 time off.</summary>
		public short ActionId { get; set; }
		/// <summary>Saves an entry that is out of the usual order.</summary>
		public bool ConfirmUnusual { get; set; }
		public DateOnly? PtoStartDate { get; set; }
		public DateOnly? PtoEndDate { get; set; }
		/// <summary>The type in Time Off: 1 paid time off, 3 sick leave, 6 parental leave, 8 other.</summary>
		public short? PtoTypeId { get; set; }
		public string? PtoOtherType { get; set; }
		public string? PtoNote { get; set; }

		public static readonly short[] PtoTypes = [TimeOffType.Paid, 3, 6, TimeOffType.Other];

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			foreach (var problem in ValidateCapture()) yield return problem;
			if (ActionId is < 1 or > KioskAction.Max) yield return new("Choose an action.", [nameof(ActionId)]);
			if (ActionId != KioskAction.Pto) yield break;
			if (PtoTypeId is not { } type || !PtoTypes.Contains(type)) yield return new("Choose a leave type.", [nameof(PtoTypeId)]);
			var other = WorkOrderRules.Text(PtoOtherType);
			if (PtoTypeId == TimeOffType.Other && other == null) yield return new("Describe the type of leave.", [nameof(PtoOtherType)]);
			else if (other?.Length > TimeOffLimits.OtherType) yield return new($"Use at most {TimeOffLimits.OtherType} characters.", [nameof(PtoOtherType)]);
			if (PtoStartDate == null) yield return new("Choose the first day.", [nameof(PtoStartDate)]);
			if (PtoEndDate == null) yield return new("Choose the last day.", [nameof(PtoEndDate)]);
			else if (PtoEndDate < PtoStartDate) yield return new("The last day cannot be before the first.", [nameof(PtoEndDate)]);
			if (WorkOrderRules.Text(PtoNote)?.Length > TimeOffLimits.Reason) yield return new($"Use at most {TimeOffLimits.Reason} characters.", [nameof(PtoNote)]);
		}
	}

	public class KioskGuestCreateDto : KioskCaptureDto, IValidatableObject
	{
		public string? GuestName { get; set; }
		public string? Visiting { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			foreach (var problem in ValidateCapture()) yield return problem;
			var name = WorkOrderRules.Text(GuestName);
			if (name is not { Length: >= 2 }) yield return new("Enter your full name.", [nameof(GuestName)]);
			else if (name.Length > KioskLimits.Name) yield return new($"Use at most {KioskLimits.Name} characters.", [nameof(GuestName)]);
			var visiting = WorkOrderRules.Text(Visiting);
			if (visiting is not { Length: >= 2 }) yield return new("Say whom you are here to see.", [nameof(Visiting)]);
			else if (visiting.Length > KioskLimits.Name) yield return new($"Use at most {KioskLimits.Name} characters.", [nameof(Visiting)]);
		}
	}

	public class KioskEntryDto
	{
		public int Id { get; set; }
		public int UserId { get; set; }
		public string? PersonName { get; set; }
		public string? Department { get; set; }
		public short ActionId { get; set; }
		public DateTime OccurredDate { get; set; }
		public bool IsUnusual { get; set; }
		public bool HasPhoto { get; set; }
		public short? NoPhotoReasonId { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public double? AccuracyMeters { get; set; }
		/// <summary>1 submitted, 2 approved, 3 declined, 4 pending, 5 cancelled; for time off it follows the request.</summary>
		public short StatusId { get; set; }
		/// <summary>The request in Time Off, shown as TO-1001.</summary>
		public int? PtoNumber { get; set; }
		public short? PtoTypeId { get; set; }
		public string? PtoOtherType { get; set; }
		public DateOnly? PtoStartDate { get; set; }
		public DateOnly? PtoEndDate { get; set; }
		/// <summary>Who is signed in on the device.</summary>
		public string? RecordedByName { get; set; }
		public string? StatusByName { get; set; }
		public DateTime? StatusDate { get; set; }
		public string? StatusNote { get; set; }
		/// <summary>Only when one entry is read.</summary>
		public List<KioskChangeDto>? Changes { get; set; }
	}

	public class KioskChangeDto
	{
		public short FromStatusId { get; set; }
		public short ToStatusId { get; set; }
		public string? Note { get; set; }
		public string? ChangedByName { get; set; }
		public DateTime ChangedDate { get; set; }
	}

	public class KioskEntryPageDto
	{
		public required List<KioskEntryDto> Items { get; set; }
		public int TotalMatching { get; set; }
	}

	public class KioskStatusChangeDto : IValidatableObject
	{
		public short StatusId { get; set; }
		/// <summary>The status that was on screen.</summary>
		public short SeenStatusId { get; set; }
		/// <summary>Required to decline.</summary>
		public string? Note { get; set; }

		public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
		{
			if (StatusId is < 1 or > KioskStatus.Max) yield return new("Choose a status.", [nameof(StatusId)]);
			var note = WorkOrderRules.Text(Note);
			if (StatusId == KioskStatus.Declined && note == null) yield return new("Add a note that explains why it is declined.", [nameof(Note)]);
			else if (note?.Length > KioskLimits.Note) yield return new($"Use at most {KioskLimits.Note} characters.", [nameof(Note)]);
		}
	}

	public class KioskGuestDto
	{
		public int Id { get; set; }
		public required string GuestName { get; set; }
		public required string Visiting { get; set; }
		public DateTime OccurredDate { get; set; }
		public bool HasPhoto { get; set; }
		public short? NoPhotoReasonId { get; set; }
		public double? Latitude { get; set; }
		public double? Longitude { get; set; }
		public double? AccuracyMeters { get; set; }
		public string? RecordedByName { get; set; }
	}

	public class KioskGuestPageDto
	{
		public required List<KioskGuestDto> Items { get; set; }
		public int TotalMatching { get; set; }
	}

	public class KioskDepartmentDto
	{
		public int Id { get; set; }
		public string? Name { get; set; }
	}

	/// <summary>The figures of all entries of the company; no filter changes them.</summary>
	public class KioskSummaryDto
	{
		public int Total { get; set; }
		public int Submitted { get; set; }
		public int Approved { get; set; }
		public int Pending { get; set; }
		/// <summary>The departments of people with entries, for the filter.</summary>
		public required List<KioskDepartmentDto> Departments { get; set; }
	}
}
