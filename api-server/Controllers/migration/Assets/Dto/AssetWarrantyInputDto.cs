namespace api_server.Assets
{
	/// <summary>
	/// One warranty in the full list sent with an asset (POST / PATCH <c>Warranties</c>). <see cref="Id"/> present = this row of the asset is kept and updated; absent = a new row; a stored row
	/// that is not in the list is deleted. Distance is in metres and engine time in seconds. All rules are in <see cref="AssetWarrantyRules.Validate"/> (keys <c>Warranties[i].Field</c>).
	/// </summary>
	public class AssetWarrantyInputDto
	{
		/// <summary>An existing warranty of this asset. On create, any id answers 400 <c>WarrantyNotFound</c>.</summary>
		public int? Id { get; set; }
		/// <summary><see cref="db_model.Assets.AssetWarrantyType"/> id; required.</summary>
		public short WarrantyTypeId { get; set; }
		public string? Provider { get; set; }
		/// <summary>Policy / contract number.</summary>
		public string? PolicyNumber { get; set; }
		public DateOnly? StartDate { get; set; }
		/// <summary>The last covered day.</summary>
		public DateOnly? ExpiryDate { get; set; }
		/// <summary>Distance limit in metres (greater than 0).</summary>
		public double? ExpiryMeters { get; set; }
		/// <summary>Engine-hours limit in seconds (greater than 0).</summary>
		public double? ExpiryEngineSeconds { get; set; }
		public string? Notes { get; set; }
	}
}
