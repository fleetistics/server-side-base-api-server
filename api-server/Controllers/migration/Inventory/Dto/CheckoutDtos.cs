namespace api_server.Inventory
{
	public sealed class CheckoutRowDto
	{
		public int Id { get; set; }
		/// <summary>Set for a single item; otherwise <see cref="AssemblyId"/> is.</summary>
		public int? ItemId { get; set; }
		public int? AssemblyId { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>The part number or the kit code.</summary>
		public string Code { get; set; } = default!;
		public bool HasPicture { get; set; }
		public int PartCount { get; set; }
		/// <summary>Units of the item, or kits.</summary>
		public int Quantity { get; set; }
		/// <summary>The units behind it: parts times quantity.</summary>
		public long Units { get; set; }
		public int PersonUserId { get; set; }
		public string PersonName { get; set; } = default!;
		/// <summary>The person is no longer a member of the company.</summary>
		public bool PersonLeft { get; set; }
		/// <summary>While a member.</summary>
		public string? PersonRole { get; set; }
		public string? AssetJob { get; set; }
		public string? OrgUnitName { get; set; }
		public DateOnly OutDate { get; set; }
		public DateOnly DueDate { get; set; }
		public DateOnly? ReturnedDate { get; set; }
		public bool ReminderOn { get; set; }
		/// <summary>How many days before the due date the reminders start; absent without a reminder.</summary>
		public short? ReminderDays { get; set; }
	}

	/// <summary>The wanted reminder of a check-out.</summary>
	public sealed class CheckoutReminderDto
	{
		public bool IsOn { get; set; }
		/// <summary>1, 2, 3 or 7.</summary>
		public short DaysBefore { get; set; }
	}

	/// <summary>The latest reminder notice about a check-out.</summary>
	public sealed class CheckoutLastReminderDto
	{
		public DateTime Date { get; set; }
		/// <summary>Of its email: 1 waiting and on as in the other outboxes; absent when only the bell was used.</summary>
		public short? EmailStatusId { get; set; }
		public string? Problem { get; set; }
	}

	public sealed class CheckoutRemindResultDto
	{
		public int People { get; set; }
		public int Checkouts { get; set; }
		/// <summary>Due check-outs left out because they were already reminded today.</summary>
		public int AlreadyReminded { get; set; }
	}

	public sealed class CheckoutPageDto
	{
		public required List<CheckoutRowDto> Items { get; set; }
		public int Total { get; set; }
		/// <summary>Every check-out of the company, without the filters.</summary>
		public int All { get; set; }
		/// <summary>The company's day, by which the dates are judged.</summary>
		public required DateOnly Today { get; set; }
	}

	public sealed class CheckoutSummaryDto
	{
		public int Active { get; set; }
		public long UnitsOut { get; set; }
		public int DueSoon { get; set; }
		public int Overdue { get; set; }
	}

	public sealed class CheckoutPartDto
	{
		public int ItemId { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public string? LocationName { get; set; }
		public bool HasPicture { get; set; }
		/// <summary>Units of this part in one unit or kit.</summary>
		public int Quantity { get; set; }
		/// <summary>Units of this part in the whole check-out.</summary>
		public long Units { get; set; }
	}

	public sealed class CheckoutDto
	{
		public required CheckoutRowDto Row { get; set; }
		public string? PersonEmail { get; set; }
		public string? Note { get; set; }
		public string? CreatedBy { get; set; }
		public DateTime CreationDate { get; set; }
		public short? ReturnStateId { get; set; }
		public string? ReturnedBy { get; set; }
		public DateTime? ReturnRecordedDate { get; set; }
		public required DateOnly Today { get; set; }
		public required List<CheckoutPartDto> Parts { get; set; }
		public CheckoutLastReminderDto? LastReminder { get; set; }
	}

	public sealed class CreateCheckoutDto
	{
		/// <summary>A single item, or a kit with the version that was shown.</summary>
		public int? ItemId { get; set; }
		public int? AssemblyId { get; set; }
		public int? AssemblyVersion { get; set; }
		public int Quantity { get; set; }
		public int PersonUserId { get; set; }
		public DateOnly? OutDate { get; set; }
		public DateOnly? DueDate { get; set; }
		public string? AssetJob { get; set; }
		public string? Note { get; set; }
		/// <summary>Absent: reminders are off.</summary>
		public CheckoutReminderDto? Reminder { get; set; }
	}

	public sealed class CreateCheckoutResultDto
	{
		public int Id { get; set; }
	}

	public sealed class ReturnCheckoutDto
	{
		public DateOnly? Date { get; set; }
		/// <summary>1 NA, 2 operational, 3 out of service, 4 end of life.</summary>
		public short StateId { get; set; }
	}

	public sealed class CheckoutPersonDto
	{
		public int UserId { get; set; }
		public string Name { get; set; } = default!;
		public string? Role { get; set; }
		public bool Left { get; set; }
	}

	public sealed class CheckoutItemOptionDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public int OnHand { get; set; }
		public decimal UnitCost { get; set; }
		public string? LocationName { get; set; }
		public bool HasPicture { get; set; }
	}

	public sealed class AssemblyPartDto
	{
		public int ItemId { get; set; }
		public string Name { get; set; } = default!;
		public string PartNumber { get; set; } = default!;
		public string? LocationName { get; set; }
		public bool HasPicture { get; set; }
		/// <summary>Units in one kit.</summary>
		public int Quantity { get; set; }
		public int OnHand { get; set; }
		public decimal UnitCost { get; set; }
		/// <summary>Units of this item that are out in kits, of any kit.</summary>
		public long OutInKits { get; set; }
		/// <summary>False once the item is archived or has become a service.</summary>
		public bool Usable { get; set; }
	}

	public sealed class AssemblyDto
	{
		public int Id { get; set; }
		public string Name { get; set; } = default!;
		public string Code { get; set; } = default!;
		public int? LocationId { get; set; }
		public string? LocationName { get; set; }
		public int? OrgUnitId { get; set; }
		public string? OrgUnitName { get; set; }
		public string? Note { get; set; }
		public int Version { get; set; }
		public int UnitsPerKit { get; set; }
		public decimal KitValue { get; set; }
		/// <summary>Kits that can be made from the stock on hand.</summary>
		public int Buildable { get; set; }
		/// <summary>Kits that are out.</summary>
		public int OutNow { get; set; }
		public bool EverCheckedOut { get; set; }
		public required List<AssemblyPartDto> Parts { get; set; }
	}

	public sealed class AssemblyPageDto
	{
		public required List<AssemblyDto> Items { get; set; }
		public int Total { get; set; }
		/// <summary>Every kit of the company that is not archived, without the filters.</summary>
		public int All { get; set; }
	}

	public sealed class AssemblyPartWriteDto
	{
		public int ItemId { get; set; }
		public int Quantity { get; set; }
	}

	public class CreateAssemblyDto
	{
		public string? Name { get; set; }
		/// <summary>Empty: one is made.</summary>
		public string? Code { get; set; }
		public int? LocationId { get; set; }
		public int? OrgUnitId { get; set; }
		public string? Note { get; set; }
		public List<AssemblyPartWriteDto>? Parts { get; set; }
	}

	public sealed class UpdateAssemblyDto : CreateAssemblyDto
	{
		public int Version { get; set; }
	}

	public sealed class CreateAssemblyResultDto
	{
		public int Id { get; set; }
	}
}
