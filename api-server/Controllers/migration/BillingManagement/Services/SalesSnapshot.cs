using System.Text.Json;

namespace api_server.BillingManagement
{
	/// <summary>One line of a sales quote as it was shown.</summary>
	public sealed record SalesSnapshotLine(int ProductId, string Sku, string? PartNumber, string Name, string? Description, string Unit, string? SectionName, int Quantity, decimal UnitPrice, decimal ListPrice,
		decimal LineAmount, bool IsRecurring, bool Taxable, int? TierFromQty, bool IsManualPrice, short Reduction, short? DeliveryId, int StartDays);

	/// <summary>A sales quote as the customer sees it. A revision stores it, and a signature stores it inside <see cref="SalesSignedCopy"/>; both never change.</summary>
	public sealed record SalesSnapshot(string Number, int RevisionNo, string SellerName, string BuyerCompanyName, string ContactName, List<SalesSnapshotLine> Lines, decimal Subtotal, decimal TaxRate,
		decimal TaxAmount, decimal Total, decimal Credit, decimal Due, decimal RecurringMonthly, string PaymentTerm, string? ShipToAddress, string? CustomerNotes, DateOnly IssueDate, DateOnly ExpiryDate,
		string? PromotionCode, int TermsVersionId, string TermsTitle, string TermsVersion, string TermsSha256);

	/// <summary>What was signed, and who signed it.</summary>
	public sealed record SalesSignedCopy(SalesSnapshot Quote, string Agreement, string SignerName, int UserId, string UserName, DateTime SignedAt, string? IpAddress);

	/// <summary>The stored text of a snapshot: the properties in the order they are declared. The SHA-256 is over this text.</summary>
	public static class SalesContent
	{
		public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

		public static T Read<T>(string content) => JsonSerializer.Deserialize<T>(content, Options)!;

		private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
	}
}
