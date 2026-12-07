using System.Diagnostics.CodeAnalysis;
using db_model.UserManagement;

namespace api_server.Users
{
	public class UserSettingsDto
	{
		// For JSON: with only the mapping constructor, System.Text.Json would use it and ignore 'required' in the OpenAPI schema.
		public UserSettingsDto() { }

		[SetsRequiredMembers]
		public UserSettingsDto(UserSettings model)
		{
			Name = model.Name;
			Value = model.Value;
		}

		public required string Name { get; set; }
		public string? Value { get; set; }
	}
}
