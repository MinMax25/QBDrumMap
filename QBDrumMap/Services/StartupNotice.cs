using System.Diagnostics;
using System.Globalization;
using Avalonia.Threading;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.Settings;
using QBDrumMap.Models;

namespace QBDrumMap.Services;

public static class StartupNotice
{
    #region Dialog

    public static GenericDialog CreateDialog(string title, string message, DialogType type)
    {
        var options = GenericDialogOptions.Create(type, message, title);

        var vm = new GenericDialogViewModel
        {
            Title = options.Title,
            Message = options.Message,
            Icon = options.Icon,
            IconColor = options.IconColor,
            ShowCancel = false
        };

        var dialog = new GenericDialog { DataContext = vm };
        vm.CompletionSource.Task.ContinueWith(_ => Dispatcher.UIThread.Post(dialog.Close));
        return dialog;
    }

    public static void ShowAndWait(GenericDialog dialog)
    {
        var frame = new DispatcherFrame();
        dialog.Closed += (_, _) => frame.Continue = false;
        dialog.Show();
        Dispatcher.UIThread.PushFrame(frame);
    }

    public static bool TryShowAndWait(GenericDialog dialog)
    {
        try
        {
            ShowAndWait(dialog);
            return true;
        }
        catch (Exception ex)
        {
            Trace.TraceError($"Failed to show the notice dialog: {ex}");
            return false;
        }
    }

    #endregion

    #region Message

    public static string InvalidFile(string filePath, string backupPath)
    {
        return Format(() => QBDrumMap.Resources.Setting_Notice_FileInvalid, filePath, backupPath);
    }

    public static string InvalidLanguage(string languageCode)
    {
        return Format(() => QBDrumMap.Resources.Setting_Notice_LanguageInvalid, languageCode);
    }

    public static string UnavailableLanguage(string languageCode)
    {
        return Format(() => QBDrumMap.Resources.Language_Notice_LanguageUnavailable, languageCode);
    }

    public static string DisabledPackLanguage(string languageCode)
    {
        return Format(() => QBDrumMap.Resources.Language_Notice_LanguagePackDisabled, languageCode);
    }

    public static string PackErrors(IReadOnlyList<LanguagePackError> errors)
    {
        var lines = new List<string> { LocalizationManager.Instance.Require(() => QBDrumMap.Resources.Language_Notice_PackErrors) };

        foreach (var error in errors)
        {
            lines.Add(string.Empty);
            lines.Add(Format(() => QBDrumMap.Resources.Language_Notice_PackErrorItem, error.FolderName, error.Path, error.Reason));
        }

        return string.Join(Environment.NewLine, lines);
    }

    public static string FromReport(string filePath, SettingLoadReport report)
    {
        var messages = new List<string>();

        if (report.IsFileInvalid)
        {
            messages.Add(InvalidFile(filePath, report.BackupPath));
        }

        var fallbackCode = report.InvalidLanguage ?? report.UnavailableLanguage;
        if (fallbackCode != null)
        {
            var isDisabledPack = report.HasPackErrors
                && report.PackErrors.Any(e => string.Equals(e.FolderName, fallbackCode, StringComparison.OrdinalIgnoreCase));

            messages.Add(isDisabledPack ? DisabledPackLanguage(fallbackCode)
                : report.IsLanguageInvalid ? InvalidLanguage(fallbackCode)
                : UnavailableLanguage(fallbackCode));
        }

        if (report.HasPackErrors)
        {
            messages.Add(PackErrors(report.PackErrors));
        }

        return messages.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, messages);
    }

    // 設定ファイル以外の起動失敗（Host構築・起動など）。設定ファイル用の文言を使わない
    public static string HostFailure(Exception exception)
    {
        return Format(() => QBDrumMap.Resources.Startup_Error_Failed, Reason(exception));
    }

    public static string StartupFailure(Exception exception, string filePath)
    {
        return exception switch
        {
            SettingBackupException backup => Format(() => QBDrumMap.Resources.Setting_Error_BackupFailed, backup.FilePath, Reason(backup)),
            SettingStoreException store => Format(() => QBDrumMap.Resources.Setting_Error_ReadFailed, store.FilePath, Reason(store)),
            _ => Format(() => QBDrumMap.Resources.Setting_Error_ReadFailed, filePath, Reason(exception)),
        };
    }

    public static string SaveFailure(SettingSaveException exception)
    {
        return Format(() => QBDrumMap.Resources.Setting_Error_SaveFailed, exception.FilePath, Reason(exception));
    }

    private static string Reason(Exception exception)
    {
        return exception.InnerException?.Message ?? exception.Message;
    }

    private static string Format(System.Linq.Expressions.Expression<Func<string>> resource, params object[] args)
    {
        var template = LocalizationManager.Instance.Require(resource);
        return string.Format(CultureInfo.CurrentCulture, template, args);
    }

    #endregion
}
