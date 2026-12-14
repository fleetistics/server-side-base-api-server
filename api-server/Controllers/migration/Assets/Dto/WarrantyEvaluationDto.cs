namespace api_server.Assets
{
	/// <summary>
	/// The computed status of one warranty (never stored): the limits in the order date, distance, hours, and the verdict. A warranty ends at whichever limit comes first.
	/// </summary>
	public class WarrantyEvaluationDto
	{
		/// <summary><see cref="WarrantyStatus"/>: 1 active, 2 expiring soon, 3 expired, 4 no limit set, 5 no coverage (report rows without a warranty).</summary>
		public short StatusId { get; set; }
		/// <summary>
		/// <see cref="WarrantyLimitKind"/> of the limit that decides: the first expired limit (Expired), the first limit that is soon (ExpiringSoon); for Active only when the warranty has exactly one limit.
		/// Absent otherwise (several limits: "first of ...").
		/// </summary>
		public short? EndsByKindId { get; set; }
		/// <summary>Empty for "no limit set" and "no coverage".</summary>
		public List<WarrantyLimitDto> Limits { get; set; } = new();
	}
}
