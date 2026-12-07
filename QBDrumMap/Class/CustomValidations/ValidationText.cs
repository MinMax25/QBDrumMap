using libQBAvalonia.Localization;

namespace QBDrumMap.Class.CustomValidations;

internal static class ValidationText
{
    public static string Get(string key, string fallback) => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    public static string Name(string key) => LocalizationManager.Instance[$"QBDrumMap.Name.{key}"] ?? key;
}
