using System.ComponentModel.DataAnnotations;

using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Class.CustomValidations;

public class ValidateArticulation
    : ValidationAttribute
{
    protected override ValidationResult IsValid(object value, ValidationContext validationContext)
    {
        if (validationContext?.ObjectInstance is not Articulation articulation)
            return ValidationResult.Success;

        string str = $"{value}";

        if (str.Length < 1 || str.Length > ExModel.NAME_MAX_LENGTH)
        {
            return new ValidationResult(string.Format(ValidationText.Get("LengthBetween", "{0} must be between {1} and {2} characters."), ValidationText.Name("Articulation"), 1, ExModel.NAME_MAX_LENGTH));
        }

        if (articulation.Owner != null && articulation.Owner.Parts.SelectMany(x => x.Articulations).Where(x => x.ID != articulation.ID && x.Name == articulation.Name).Any())
        {
            return new ValidationResult(string.Format(ValidationText.Get("DuplicateNaem", "{0} already exists."), $"{value}"));
        }

        return ValidationResult.Success;
    }
}
