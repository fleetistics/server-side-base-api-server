using System.ComponentModel.DataAnnotations;
using api_server.core;

namespace api_server.CompanySettings
{
	/// <summary>
	/// Length limits of the incoming company setting. The column itself is unbounded (shared with user settings), so the numbers
	/// live here and not in db-model.
	/// </summary>
	public static class CompanySettingLimits
	{
		public const int Name = 64;
		public const int Value = 4000;
	}

	public class CompanySettingPutDto
	{
		[Required, MaxLength(CompanySettingLimits.Name)]
		public required string Name { get; set; }

		/// <summary>JSON text of the value (see the list of names). A null Value removes the company value, so the global default applies again.</summary>
		[MeaningfulNull, MaxLength(CompanySettingLimits.Value)]
		public string? Value { get; set; }
	}
}
