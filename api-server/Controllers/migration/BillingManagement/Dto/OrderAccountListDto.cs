namespace api_server.BillingManagement
{
	public class OrderAccountListDto
	{
		public required List<OrderAccountDto> Items { get; set; }
		/// <summary>More accounts match than the limit.</summary>
		public required bool HasMore { get; set; }
	}
}
