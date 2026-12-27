namespace db_model.FormBuilder
{
	public static class FormStatus
	{
		public const short Draft = 1;
		public const short Active = 2;
		public const short Inactive = 3;
		public const short Max = Inactive;
	}

	public static class FormCategory
	{
		public const short Delivery = 1;
		public const short ServiceOrder = 2;
		public const short Trucking = 3;
		public const short Inspection = 4;
		public const short General = 5;
		public const short Max = General;

		/// <summary>The names the search looks in; index 0 is category 1.</summary>
		public static readonly string[] Names = ["Delivery", "Service Order", "Trucking", "Inspection", "General"];
	}

	public static class FormFieldType
	{
		public const short ShortText = 1;
		public const short LongText = 2;
		public const short Email = 3;
		public const short Phone = 4;
		public const short Address = 5;
		public const short Number = 6;
		public const short Currency = 7;
		public const short OrderNumber = 8;
		public const short Date = 9;
		public const short Time = 10;
		public const short DateAndTime = 11;
		public const short Dropdown = 12;
		public const short Checkbox = 13;
		public const short Radio = 14;
		public const short Signature = 15;
		public const short File = 16;
		public const short Heading = 17;
		public const short Divider = 18;
		public const short Max = Divider;

		public static bool HasPlaceholder(short type) => type is >= ShortText and <= OrderNumber;
		public static bool HasOptions(short type) => type is Dropdown or Checkbox or Radio;
		/// <summary>Heading and divider only lay the form out.</summary>
		public static bool TakesAnswer(short type) => type is not (Heading or Divider);
	}

	public static class FormLogoPosition
	{
		public const short Left = 1;
		public const short Center = 2;
		public const short Right = 3;
		public const short Max = Right;
	}

	public static class FormLogoSize
	{
		public const short Small = 1;
		public const short Medium = 2;
		public const short Large = 3;
		public const short Max = Large;
	}

	public static class FormLimits
	{
		public const int Name = 120;
		public const int Description = 500;
		public const int Label = 200;
		public const int Placeholder = 200;
		public const int HelpText = 500;
		public const int Fields = 200;
		public const int Options = 100;
		public const int PageSize = 25;
		public const int LogoBytes = 2 * 1024 * 1024;
		/// <summary>The long side of a logo that keeps its transparency.</summary>
		public const int LogoLongSide = 800;
	}
}
