using System.Diagnostics.CodeAnalysis;
using db_model.UserManagement;

namespace api_server.CompanySettings
{
	/// <summary>One company default: <see cref="Value"/> is JSON text, the same format the portal writes for user settings.</summary>
	public class CompanySettingDto
	{
		// For JSON: with only the mapping constructor, System.Text.Json would use it and ignore 'required' in the OpenAPI schema.
		public CompanySettingDto() { }

		[SetsRequiredMembers]
		public CompanySettingDto(UserSettings model)
		{
			Name = model.Name;
			Value = model.Value;
		}

		public required string Name { get; set; }

		/// <summary>JSON text. Absent in the answer to a removal.</summary>
		public string? Value { get; set; }
	}
}
