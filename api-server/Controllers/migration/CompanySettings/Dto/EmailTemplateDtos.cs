namespace api_server.CompanySettings
{
	public class EmailTemplateDto
	{
		/// <summary>1 new quote, 2 revised quote, 3 quote reminder, 4 document to sign, 5 reminder to sign.</summary>
		public short KindId { get; set; }
		public string Name { get; set; } = default!;
		/// <summary>False while the standard text is used.</summary>
		public bool IsCustom { get; set; }
		public string Subject { get; set; } = default!;
		public string Text { get; set; } = default!;
		/// <summary>What always follows the text, with invented values, for the preview.</summary>
		public string ExampleFacts { get; set; } = default!;
	}

	public class EmailTemplateSaveDto
	{
		public string? Subject { get; set; }
		public string? Text { get; set; }
	}
}
