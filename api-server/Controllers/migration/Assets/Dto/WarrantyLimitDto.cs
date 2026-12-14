namespace api_server.Assets
{
	/// <summary>One limit of a warranty and how far it is from ending.</summary>
	public class WarrantyLimitDto
	{
		/// <summary><see cref="WarrantyLimitKind"/>: 1 date, 2 distance, 3 engine hours.</summary>
		public short KindId { get; set; }
		/// <summary><see cref="WarrantyLimitState"/>: 1 ok, 2 soon, 3 expired, 4 no reading.</summary>
		public short StateId { get; set; }
		/// <summary>What is left: whole days (date), metres (distance) or seconds (hours); negative = over the limit. Absent when the asset has no reading for the meter.</summary>
		public double? Left { get; set; }
	}
}
