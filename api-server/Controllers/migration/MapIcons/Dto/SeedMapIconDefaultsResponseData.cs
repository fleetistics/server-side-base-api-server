namespace api_server.MapIcons
{
	/// <summary>One slot of the platform defaults and the library icon it points at.</summary>
	public class MapIconDefaultSlotDto
	{
		public MapIconDefaultSlotDto() { }

		public MapIconDefaultSlotDto(MapIconDefaults.Slot slot)
		{
			CategoryId = slot.CategoryId;
			KindId = slot.KindId;
			StateId = slot.StateId;
			IconCode = slot.IconCode;
			ColorId = slot.ColorId;
		}

		public short CategoryId { get; set; }
		/// <summary>Null = every kind of the category.</summary>
		public short? KindId { get; set; }
		/// <summary>Null = every state.</summary>
		public short? StateId { get; set; }
		/// <summary>The pack code of the library icon.</summary>
		public string IconCode { get; set; } = default!;
		public short ColorId { get; set; }
	}

	/// <summary>What seeding the platform defaults did, or with <c>DryRun</c> would do (POST /api/map-icons/defaults/seed).</summary>
	public class SeedMapIconDefaultsResponseData
	{
		public bool DryRun { get; set; }
		/// <summary>Slots that were (or would be) added.</summary>
		public List<MapIconDefaultSlotDto> Created { get; set; } = [];
		/// <summary>Slots that already have a platform row; they are never changed, so an owner's own choice stays.</summary>
		public int Existing { get; set; }
		/// <summary>Slots left out and why: an icon that is not in the library yet, or has no file in the wanted colour. Import the pack and run again.</summary>
		public List<string> Problems { get; set; } = [];
	}
}
