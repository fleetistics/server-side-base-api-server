namespace api_server.BillingManagement
{
	/// <summary>A person of an account company in the seller's Contacts, who can be the contact of an order.</summary>
	public class OrderContactDto
	{
		public required int UserId { get; set; }
		public required string Name { get; set; }
		public string? Email { get; set; }
		/// <summary>The contact info mobile, else the user's phone.</summary>
		public string? Phone { get; set; }
	}
}
