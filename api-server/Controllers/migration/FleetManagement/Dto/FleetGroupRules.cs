using System.ComponentModel.DataAnnotations;
using db_model.FleetManagement;

namespace api_server.FleetManagement
{
	/// <summary>The field rules shared by the create and patch bodies. Texts are judged after trimming.</summary>
	internal static class FleetGroupRules
	{
		public static IEnumerable<ValidationResult> CheckName(string? name)
		{
			var length = name?.Trim().Length ?? 0;
			if (length == 0) yield return new ValidationResult("Enter a group name.", [nameof(FleetGroupCreateDto.Name)]);
			else if (length > FleetGroupLimits.Name) yield return new ValidationResult($"Use at most {FleetGroupLimits.Name} characters.", [nameof(FleetGroupCreateDto.Name)]);
		}

		public static IEnumerable<ValidationResult> CheckDescription(string? description)
		{
			if ((description?.Trim().Length ?? 0) > FleetGroupLimits.Description)
				yield return new ValidationResult($"Use at most {FleetGroupLimits.Description} characters.", [nameof(FleetGroupCreateDto.Description)]);
		}

		public static IEnumerable<ValidationResult> CheckColor(string? color)
		{
			if (color == null || !FleetGroupColors.All.Contains(color))
				yield return new ValidationResult("Choose one of the group colors.", [nameof(FleetGroupCreateDto.Color)]);
		}
	}
}
