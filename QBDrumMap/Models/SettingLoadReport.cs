using libQBAvalonia.Localization;

namespace QBDrumMap.Models;

public sealed record SettingLoadReport(
    string BackupPath,
    string InvalidLanguage,
    string UnavailableLanguage = null,
    IReadOnlyList<LanguagePackError> PackErrors = null)
{
    public bool IsFileInvalid => BackupPath != null;

    public bool IsLanguageInvalid => InvalidLanguage != null;

    public bool IsLanguageUnavailable => UnavailableLanguage != null;

    public bool HasPackErrors => PackErrors is { Count: > 0 };
}
