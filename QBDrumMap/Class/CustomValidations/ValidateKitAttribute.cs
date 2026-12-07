using System.ComponentModel.DataAnnotations;

using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Class.CustomValidations;

public class ValidateKitAttribute
    : ValidationAttribute
{
    protected override ValidationResult IsValid(object value, ValidationContext validationContext)
    {
        if (validationContext?.ObjectInstance is not Kit kit)
            return ValidationResult.Success;

        string str = $"{value}";

        if (str.Length < 1 || str.Length > ExModel.NAME_MAX_LENGTH)
        {
            return new ValidationResult(string.Format(ValidationText.Get("LengthBetween", "{0} must be between {1} and {2} characters."), ValidationText.Name("Kit"), 1, ExModel.NAME_MAX_LENGTH));
        }

        if (kit.Owner != null && kit.Owner.Plugins.SelectMany(x => x.Kits).Where(x => x.ID != kit.ID && x.Name == kit.Name).Any())
        {
            return new ValidationResult(string.Format(ValidationText.Get("DuplicateNaem", "{0} already exists."), $"{value}"));
        }

        return ValidationResult.Success;
    }
}
