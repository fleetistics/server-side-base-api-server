using System.Text.Json;
using System.Text.Json.Serialization;

namespace api_server.BillingManagement
{
	/// <summary>One line of a sales quote as it was shown.</summary>
	public sealed record SalesSnapshotLine(int ProductId, string Sku, string? PartNumber, string Name, string? Description, string Unit, string? SectionName, int Quantity, decimal UnitPrice, decimal ListPrice,
		decimal LineAmount, bool IsRecurring, bool Taxable, int? TierFromQty, bool IsManualPrice, short Reduction, short? DeliveryId, int StartDays);

	/// <summary>A sales quote as the customer sees it. A revision stores it, and a signature stores it inside <see cref="SalesSignedCopy"/>; both never change.</summary>
	public sealed record SalesSnapshot(string Number, int RevisionNo, string SellerName, string BuyerCompanyName, string ContactName, List<SalesSnapshotLine> Lines, decimal Subtotal, decimal TaxRate,
		decimal TaxAmount, decimal Total, decimal Credit, decimal Due, decimal RecurringMonthly, string PaymentTerm, string? ShipToAddress, string? CustomerNotes, DateOnly IssueDate, DateOnly ExpiryDate,
		string? PromotionCode, int TermsVersionId, string TermsTitle, string TermsVersion, string TermsSha256, string? AccessFeeNote = null,
		// Left out when false, so the text and hash of a quote without it stay as they were.
		[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool TaxLater = false);

	/// <summary>What was signed, and who signed it. The values from <see cref="ConsentText"/> on are missing in copies signed before they were recorded.</summary>
	public sealed record SalesSignedCopy(SalesSnapshot Quote, string Agreement, string SignerName, int UserId, string UserName, DateTime SignedAt, string? IpAddress,
		string? ConsentText = null, string? SignerTitle = null, string? UserAgent = null, string? TimeZone = null, string? Screen = null, List<SalesSignStep>? Steps = null, SalesSiteDto? Site = null, SalesSignPayment? Payment = null);

	/// <summary>How the customer said it will pay. The purchase order values only with a purchase order.</summary>
	public sealed record SalesSignPayment(short MethodId, string Method, string? PurchaseOrderNumber = null, DateOnly? PurchaseOrderDate = null, decimal? PurchaseOrderLimit = null, DateOnly? PurchaseOrderExpiry = null);

	/// <summary>The stored text of a snapshot: the properties in the order they are declared. The SHA-256 is over this text.</summary>
	public static class SalesContent
	{
		public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

		public static T Read<T>(string content) => JsonSerializer.Deserialize<T>(content, Options)!;

		private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
	}
}
