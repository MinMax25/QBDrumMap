using System.ComponentModel.DataAnnotations;

using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Class.CustomValidations;

public class ValidatePluginAttribute
    : ValidationAttribute
{
    protected override ValidationResult IsValid(object value, ValidationContext validationContext)
    {
        if (validationContext?.ObjectInstance is not Plugin plugin)
            return ValidationResult.Success;

        string str = $"{value}";

        if (str.Length < 1 || str.Length > ExModel.NAME_MAX_LENGTH)
        {
            return new ValidationResult(string.Format(ValidationText.Get("LengthBetween", "{0} must be between {1} and {2} characters."), ValidationText.Name("Plugin"), 1, ExModel.NAME_MAX_LENGTH));
        }

        if (plugin.Owner != null && plugin.Owner.Plugins.Where(x => x.ID != plugin.ID && x.Name == plugin.Name).Any())
        {
            return new ValidationResult(string.Format(ValidationText.Get("DuplicateNaem", "{0} already exists."), $"{value}"));
        }

        return ValidationResult.Success;
    }
}
