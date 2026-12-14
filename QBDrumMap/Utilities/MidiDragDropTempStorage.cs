using System.Diagnostics;
using System.IO;

namespace QBDrumMap.Utilities;

public static class MidiDragDropTempStorage
{
    public const string DefaultAppFolderName = "QBDrumMap";
    public const string DefaultTempFolderName = "Temp";
    private const int MaxReserveAttempts = 10000;

    public static TimeSpan DefaultRetentionPeriod { get; } = TimeSpan.FromHours(24);

    public static string GetDefaultTempDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, DefaultAppFolderName, DefaultTempFolderName);
    }

    public static string ReserveUniqueMidiFilePath(string tempDirectory, string sourceMidiPath, string kitName)
    {
        if (string.IsNullOrWhiteSpace(tempDirectory))
        {
            throw new SafeOutputPathException("Temporary output directory is empty.");
        }

        string tempFull = Path.GetFullPath(tempDirectory);
        if (Directory.Exists(tempFull) && SafeOutputPath.IsReparsePoint(tempFull))
        {
            throw new SafeOutputPathException($"Temporary output directory is a reparse point: '{tempFull}'.");
        }

        Directory.CreateDirectory(tempFull);
        if (SafeOutputPath.IsReparsePoint(tempFull))
        {
            throw new SafeOutputPathException($"Temporary output directory is a reparse point: '{tempFull}'.");
        }

        string sourceStem = Path.GetFileNameWithoutExtension(sourceMidiPath);
        string safeSource = SafeOutputPath.SanitizePathSegment(sourceStem);
        string safeKit = SafeOutputPath.SanitizePathSegment(kitName);
        string baseName = SafeOutputPath.SanitizePathSegment($"{safeSource}_{safeKit}");

        for (int counter = 0; counter < MaxReserveAttempts; counter++)
        {
            string candidateBase = counter == 0
                ? baseName
                : SafeOutputPath.AppendCollisionSuffix(baseName, counter);

            string candidatePath = SafeOutputPath.ResolveFile(tempFull, candidateBase, ".mid", checkFileSystem: true);

            try
            {
                using var stream = new FileStream(candidatePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                return candidatePath;
            }
            catch (IOException) when (File.Exists(candidatePath))
            {
                // 別のドラッグ操作または複数インスタンスとの衝突時は次の連番へ進む
            }
        }

        throw new SafeOutputPathException($"Failed to allocate a unique temporary MIDI file in '{tempFull}'.");
    }

    public static void VerifyGeneratedFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new IOException("Generated MIDI file does not exist.");
        }

        var info = new FileInfo(filePath);
        if (info.Length <= 0)
        {
            throw new IOException("Generated MIDI file is empty.");
        }
    }

    public static int CleanupExpiredTempFiles(string tempDirectory = null, TimeSpan? maxAge = null, DateTime? utcNow = null)
    {
        string targetDir = string.IsNullOrWhiteSpace(tempDirectory)
            ? GetDefaultTempDirectory()
            : Path.GetFullPath(tempDirectory);

        if (!Directory.Exists(targetDir) || SafeOutputPath.IsReparsePoint(targetDir))
        {
            return 0;
        }

        TimeSpan retention = maxAge ?? DefaultRetentionPeriod;
        DateTime now = utcNow ?? DateTime.UtcNow;
        int deletedCount = 0;

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(targetDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[MidiDragDropTempStorage] Failed to enumerate '{targetDir}': {ex.Message}");
            return 0;
        }

        foreach (string file in files)
        {
            try
            {
                if (!string.Equals(Path.GetExtension(file), ".mid", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (SafeOutputPath.IsReparsePoint(file))
                {
                    continue;
                }

                DateTime lastWriteUtc = File.GetLastWriteTimeUtc(file);
                if (now - lastWriteUtc < retention)
                {
                    continue;
                }

                File.Delete(file);
                deletedCount++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"[MidiDragDropTempStorage] Skipped deleting '{file}': {ex.Message}");
            }
        }

        return deletedCount;
    }
}
