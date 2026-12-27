using System.ComponentModel.DataAnnotations;
using api_server.FleetManagement;
using db_model.FormBuilder;

namespace api_server.FormBuilder
{
	/// <summary>The pure rules of a form. A draft may be incomplete; publishing asks for more. What needs the database is checked by the service.</summary>
	public static class FormRules
	{
		public static IEnumerable<ValidationResult> RequireVersion(string? version)
		{
			if (string.IsNullOrWhiteSpace(version)) yield return new ValidationResult("Version is required and must be the Version of the form as loaded.", ["Version"]);
		}

		public static List<ValidationResult> Validate(FormContentDto d, bool publishing)
		{
			var r = new List<ValidationResult>();
			if (WorkOrderRules.Text(d.Name) is null) Add(r, "Name", "Name the form.");
			Length(r, "Name", d.Name, FormLimits.Name);
			Length(r, "Description", d.Description, FormLimits.Description);
			if (d.CategoryId < 1 || d.CategoryId > FormCategory.Max) Add(r, "CategoryId", "Choose a category.");
			if (d.LogoPosition < 1 || d.LogoPosition > FormLogoPosition.Max) Add(r, "LogoPosition", "Choose a position.");
			if (d.LogoSize < 1 || d.LogoSize > FormLogoSize.Max) Add(r, "LogoSize", "Choose a size.");
			var fields = d.Fields ?? [];
			// Not looked into: a list this long is refused as a whole.
			if (fields.Count > FormLimits.Fields)
			{
				Add(r, "Fields", $"A form can have at most {FormLimits.Fields} fields.");
				return r;
			}

			var fieldKeys = new HashSet<Guid>();
			var optionKeys = new HashSet<Guid>();
			for (var i = 0; i < fields.Count; i++)
			{
				var at = $"Fields[{i}]";
				var f = fields[i];
				if (f == null || f.TypeId < 1 || f.TypeId > FormFieldType.Max)
				{
					Add(r, at + ".TypeId", "Unknown kind of field.");
					continue;
				}
				if (f.Key == Guid.Empty || !fieldKeys.Add(f.Key)) Add(r, at + ".Key", "Every field needs its own key.");
				if (f.TypeId == FormFieldType.Divider && WorkOrderRules.Text(f.Label) != null) Add(r, at + ".Label", "A divider has no text.");
				Length(r, at + ".Label", f.Label, FormLimits.Label);
				if (WorkOrderRules.Text(f.Placeholder) != null && !FormFieldType.HasPlaceholder(f.TypeId)) Add(r, at + ".Placeholder", "This field has no placeholder.");
				Length(r, at + ".Placeholder", f.Placeholder, FormLimits.Placeholder);
				if (WorkOrderRules.Text(f.HelpText) != null && !FormFieldType.TakesAnswer(f.TypeId)) Add(r, at + ".HelpText", "This field has no description.");
				Length(r, at + ".HelpText", f.HelpText, FormLimits.HelpText);
				if (f.IsRequired && !FormFieldType.TakesAnswer(f.TypeId)) Add(r, at + ".IsRequired", "This field cannot be required.");

				var options = f.Options ?? [];
				if (options.Count > 0 && !FormFieldType.HasOptions(f.TypeId)) Add(r, at + ".Options", "This field has no options.");
				else if (options.Count > FormLimits.Options) Add(r, at + ".Options", $"A field can have at most {FormLimits.Options} options.");
				else
				{
					var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					for (var j = 0; j < options.Count; j++)
					{
						var option = $"{at}.Options[{j}]";
						var o = options[j];
						if (o == null || o.Key == Guid.Empty || !optionKeys.Add(o.Key))
						{
							Add(r, option + ".Key", "Every option needs its own key.");
							continue;
						}
						Length(r, option + ".Label", o.Label, FormLimits.Label);
						if (!publishing) continue;
						if (WorkOrderRules.Text(o.Label) is not { } label) Add(r, option + ".Label", "Fill in or remove the empty option.");
						else if (!labels.Add(label)) Add(r, option + ".Label", "Two options are the same.");
					}
					if (publishing && FormFieldType.HasOptions(f.TypeId) && options.Count == 0) Add(r, at + ".Options", "Add at least one option.");
				}
				if (publishing && f.TypeId != FormFieldType.Divider && WorkOrderRules.Text(f.Label) is null)
				{
					Add(r, at + ".Label", f.TypeId == FormFieldType.Heading ? "Enter the heading text." : "Enter a label.");
				}
			}
			if (publishing && !fields.Any(f => f != null && FormFieldType.TakesAnswer(f.TypeId)))
			{
				Add(r, "Fields", "Add at least one field that takes an answer.");
			}
			return r;
		}

		private static void Add(List<ValidationResult> r, string field, string text) => r.Add(new ValidationResult(text, [field]));

		private static void Length(List<ValidationResult> r, string field, string? value, int max)
		{
			if (WorkOrderRules.Text(value) is { } text && text.Length > max) Add(r, field, $"Use at most {max} characters.");
		}
	}
}
