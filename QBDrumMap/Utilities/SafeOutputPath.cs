using System.IO;

namespace QBDrumMap.Utilities;

public sealed class SafeOutputPathException : InvalidOperationException
{
    public SafeOutputPathException(string message)
        : base(message)
    {
    }

    public SafeOutputPathException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public static class SafeOutputPath
{
    public const string MidiFormat0ManifestFileName = ".qbdrummap-manifest";
    private const string MidiFormat0ManifestHeader = "# QBDrumMap MIDI Format 0 Output Manifest";
    private const string FallbackSegmentName = "_unnamed";
    private const int MaxSegmentLength = 120;

    private static readonly HashSet<char> InvalidSegmentChars = CreateInvalidSegmentChars();

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static HashSet<char> CreateInvalidSegmentChars()
    {
        var set = new HashSet<char>(Path.GetInvalidFileNameChars())
        {
            '/',
            '\\',
            ':'
        };
        return set;
    }

    public static string SanitizePathSegment(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return FallbackSegmentName;
        }

        char[] buffer = new char[name.Length];
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            buffer[i] = InvalidSegmentChars.Contains(c) || char.IsControl(c) ? '_' : c;
        }

        string sanitized = TrimLeadingAndTrailingDotsOrWhitespace(new string(buffer));
        if (string.IsNullOrEmpty(sanitized))
        {
            return FallbackSegmentName;
        }

        if (IsReservedWindowsName(sanitized))
        {
            sanitized = "_" + sanitized;
        }

        if (sanitized.Length > MaxSegmentLength)
        {
            sanitized = TrimLeadingAndTrailingDotsOrWhitespace(sanitized.Substring(0, MaxSegmentLength));
            if (string.IsNullOrEmpty(sanitized))
            {
                return FallbackSegmentName;
            }
        }

        return sanitized;
    }

    public static string EnsureWithinBaseDirectory(string baseDir, string candidatePath)
    {
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            throw new SafeOutputPathException("Base output directory is empty.");
        }

        if (string.IsNullOrWhiteSpace(candidatePath))
        {
            throw new SafeOutputPathException("Target output path is empty.");
        }

        string baseFull;
        string candidateFull;
        try
        {
            baseFull = Path.GetFullPath(baseDir);
            candidateFull = Path.GetFullPath(candidatePath);
        }
        catch (Exception ex)
        {
            throw new SafeOutputPathException("Output path could not be normalized.", ex);
        }

        string baseNormalized = TrimTrailingSeparators(baseFull);
        string basePrefix = AppendDirectorySeparator(baseNormalized);
        string candidateNormalized = TrimTrailingSeparators(candidateFull);

        if (string.Equals(candidateNormalized, baseNormalized, StringComparison.OrdinalIgnoreCase))
        {
            throw new SafeOutputPathException("Target output path must be strictly inside the base output directory.");
        }

        if (!candidateFull.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new SafeOutputPathException("Target output path escapes the base output directory.");
        }

        return candidateFull;
    }

    public static void EnsureNoReparsePointsUnderBase(string baseDir, string targetPath)
    {
        string baseFull = Path.GetFullPath(baseDir);
        string targetFull = EnsureWithinBaseDirectory(baseFull, targetPath);
        string relative = Path.GetRelativePath(baseFull, targetFull);

        string[] segments = relative.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);

        string current = baseFull;
        foreach (string segment in segments)
        {
            current = Path.Combine(current, segment);
            if ((Directory.Exists(current) || File.Exists(current)) && IsReparsePoint(current))
            {
                throw new SafeOutputPathException($"Reparse point detected in output path: '{current}'.");
            }
        }
    }

    public static bool IsReparsePoint(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        FileAttributes attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return true;
        }

        if (Directory.Exists(path))
        {
            return new DirectoryInfo(path).LinkTarget != null;
        }

        if (File.Exists(path))
        {
            return new FileInfo(path).LinkTarget != null;
        }

        return false;
    }

    public static string ResolveDirectory(string baseDir, string segmentName, bool checkFileSystem = true)
    {
        string safeSegment = SanitizePathSegment(segmentName);
        string baseFull = Path.GetFullPath(baseDir);
        string targetFull = EnsureWithinBaseDirectory(baseFull, Path.Combine(baseFull, safeSegment));

        if (checkFileSystem)
        {
            EnsureNoReparsePointsUnderBase(baseFull, targetFull);
        }

        return targetFull;
    }

    public static string ResolveFile(string baseDir, string fileBaseName, string extension, bool checkFileSystem = true)
    {
        string normalizedExt = NormalizeExtension(extension);
        string safeBase = SanitizePathSegment(fileBaseName);
        string baseFull = Path.GetFullPath(baseDir);
        string targetFull = EnsureWithinBaseDirectory(baseFull, Path.Combine(baseFull, safeBase + normalizedExt));

        if (checkFileSystem)
        {
            EnsureNoReparsePointsUnderBase(baseFull, targetFull);
        }

        return targetFull;
    }

    public static void EnsureDirectoryCreated(string baseDir, string targetDir)
    {
        string targetFull = EnsureWithinBaseDirectory(baseDir, targetDir);
        EnsureNoReparsePointsUnderBase(baseDir, targetFull);

        if (!Directory.Exists(targetFull))
        {
            Directory.CreateDirectory(targetFull);
        }
    }

    public static void PrepareCleanMidiFormat0Directory(string baseDir, string convertedDir)
    {
        string baseFull = TrimTrailingSeparators(Path.GetFullPath(baseDir));
        string convertedFull = TrimTrailingSeparators(EnsureWithinBaseDirectory(baseFull, convertedDir));

        string parent = TrimTrailingSeparators(Path.GetDirectoryName(convertedFull) ?? string.Empty);
        if (!string.Equals(parent, baseFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new SafeOutputPathException("MIDI Format 0 output directory must be a direct child of the base directory.");
        }

        EnsureNoReparsePointsUnderBase(baseFull, convertedFull);

        if (!Directory.Exists(convertedFull))
        {
            Directory.CreateDirectory(convertedFull);
            return;
        }

        // Format 0 only ever writes .mid files and its own manifest directly into this folder.
        // Refuse deletion if subdirectories, reparse points, non-MIDI files, or unmanaged .mid files are present.
        if (Directory.EnumerateDirectories(convertedFull).Any())
        {
            throw new SafeOutputPathException("MIDI Format 0 output directory contains unexpected subdirectories.");
        }

        string[] existingFiles = Directory.EnumerateFiles(convertedFull).ToArray();
        if (existingFiles.Length == 0)
        {
            return;
        }

        string manifestPath = EnsureWithinBaseDirectory(convertedFull, Path.Combine(convertedFull, MidiFormat0ManifestFileName));
        if (!File.Exists(manifestPath) || IsReparsePoint(manifestPath))
        {
            throw new SafeOutputPathException("MIDI Format 0 output directory contains files not managed by QBDrumMap.");
        }

        var managedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in File.ReadAllLines(manifestPath))
        {
            string trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, MidiFormat0ManifestHeader, StringComparison.Ordinal))
            {
                continue;
            }

            managedFileNames.Add(trimmed);
        }

        var filesToDelete = new List<string>();
        foreach (string file in existingFiles)
        {
            if (string.Equals(Path.GetFullPath(file), manifestPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (IsReparsePoint(file))
            {
                throw new SafeOutputPathException($"Reparse point detected inside MIDI output directory: '{file}'.");
            }

            if (!string.Equals(Path.GetExtension(file), ".mid", StringComparison.OrdinalIgnoreCase))
            {
                throw new SafeOutputPathException($"Unrelated non-MIDI file detected inside MIDI output directory: '{file}'.");
            }

            string fileName = Path.GetFileName(file);
            if (!managedFileNames.Contains(fileName))
            {
                throw new SafeOutputPathException($"Unrelated MIDI file not created by QBDrumMap detected: '{file}'.");
            }

            filesToDelete.Add(file);
        }

        foreach (string file in filesToDelete)
        {
            File.Delete(file);
        }

        File.Delete(manifestPath);
    }

    public static void WriteMidiFormat0Manifest(string baseDir, string convertedDir, IEnumerable<string> generatedFilePaths)
    {
        string baseFull = TrimTrailingSeparators(Path.GetFullPath(baseDir));
        string convertedFull = TrimTrailingSeparators(EnsureWithinBaseDirectory(baseFull, convertedDir));
        string manifestPath = EnsureWithinBaseDirectory(convertedFull, Path.Combine(convertedFull, MidiFormat0ManifestFileName));
        EnsureNoReparsePointsUnderBase(baseFull, manifestPath);

        var lines = new List<string> { MidiFormat0ManifestHeader };
        lines.AddRange(generatedFilePaths
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase));

        if (File.Exists(manifestPath))
        {
            File.SetAttributes(manifestPath, FileAttributes.Normal);
        }

        File.WriteAllLines(manifestPath, lines, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.SetAttributes(manifestPath, FileAttributes.Hidden);
    }

    public static string AppendCollisionSuffix(string sanitizedBase, int suffixNumber)
    {
        string suffix = $"_{suffixNumber}";
        int maxBaseLen = Math.Max(1, MaxSegmentLength - suffix.Length);
        string head = sanitizedBase.Length > maxBaseLen
            ? TrimLeadingAndTrailingDotsOrWhitespace(sanitizedBase.Substring(0, maxBaseLen))
            : sanitizedBase;

        if (string.IsNullOrEmpty(head))
        {
            head = FallbackSegmentName;
        }

        return head + suffix;
    }

    private static string NormalizeExtension(string extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return string.Empty;
        }

        if (extension.IndexOfAny(new[] { '/', '\\', ':' }) >= 0
            || extension.Any(c => InvalidSegmentChars.Contains(c) || char.IsControl(c)))
        {
            throw new SafeOutputPathException($"Invalid file extension: '{extension}'.");
        }

        return extension.StartsWith('.') ? extension : "." + extension;
    }

    private static string TrimLeadingAndTrailingDotsOrWhitespace(string value)
    {
        int start = 0;
        int end = value.Length - 1;

        while (start <= end && (char.IsWhiteSpace(value[start]) || value[start] == '.'))
        {
            start++;
        }

        while (end >= start && (char.IsWhiteSpace(value[end]) || value[end] == '.'))
        {
            end--;
        }

        return start > end ? string.Empty : value.Substring(start, end - start + 1);
    }

    private static bool IsReservedWindowsName(string segment)
    {
        if (ReservedWindowsNames.Contains(segment))
        {
            return true;
        }

        int dotIndex = segment.IndexOf('.');
        if (dotIndex > 0)
        {
            string stem = segment.Substring(0, dotIndex);
            if (ReservedWindowsNames.Contains(stem))
            {
                return true;
            }
        }

        return false;
    }

    private static string TrimTrailingSeparators(string path)
    {
        string root = Path.GetPathRoot(path) ?? string.Empty;
        if (string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static string AppendDirectorySeparator(string path)
    {
        if (path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar))
        {
            return path;
        }

        return path + Path.DirectorySeparatorChar;
    }
}

public sealed class SafeOutputBatch
{
    private readonly string _baseDir;
    private readonly Dictionary<string, string> _pluginDirectories = new(StringComparer.Ordinal);
    private readonly Dictionary<FileResolutionKey, string> _resolvedFiles = new();
    private readonly HashSet<string> _usedDirectories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _usedFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _reservedExactDirPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _reservedExactFilePaths = new(StringComparer.OrdinalIgnoreCase);

    private readonly struct FileResolutionKey : IEquatable<FileResolutionKey>
    {
        public string Dir { get; }
        public string LogicalName { get; }
        public string Extension { get; }

        public FileResolutionKey(string dir, string logicalName, string extension)
        {
            Dir = dir;
            LogicalName = logicalName;
            Extension = extension;
        }

        public bool Equals(FileResolutionKey other)
        {
            return string.Equals(Dir, other.Dir, StringComparison.OrdinalIgnoreCase)
                && string.Equals(LogicalName, other.LogicalName, StringComparison.Ordinal)
                && string.Equals(Extension, other.Extension, StringComparison.OrdinalIgnoreCase);
        }

        public override bool Equals(object obj) => obj is FileResolutionKey other && Equals(other);

        public override int GetHashCode()
        {
            return HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(Dir),
                StringComparer.Ordinal.GetHashCode(LogicalName),
                StringComparer.OrdinalIgnoreCase.GetHashCode(Extension));
        }
    }

    public SafeOutputBatch(string baseDir)
    {
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            throw new SafeOutputPathException("Base output directory is empty.");
        }

        _baseDir = Path.GetFullPath(baseDir);
    }

    public void ReserveExactPluginNames(IEnumerable<string> logicalPluginNames)
    {
        foreach (string name in logicalPluginNames)
        {
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            string sanitized = SafeOutputPath.SanitizePathSegment(name);
            if (string.Equals(sanitized, name, StringComparison.Ordinal))
            {
                string candidate = SafeOutputPath.EnsureWithinBaseDirectory(_baseDir, Path.Combine(_baseDir, sanitized));
                _reservedExactDirPaths.Add(candidate);
            }
        }
    }

    public void ReserveExactFileNames(string targetDir, IEnumerable<string> logicalFileNames, string extension)
    {
        foreach (string name in logicalFileNames)
        {
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            string sanitized = SafeOutputPath.SanitizePathSegment(name);
            if (string.Equals(sanitized, name, StringComparison.Ordinal))
            {
                string candidate = SafeOutputPath.ResolveFile(targetDir, name, extension, checkFileSystem: false);
                _reservedExactFilePaths.Add(candidate);
            }
        }
    }

    public string ResolvePluginDirectory(string logicalPluginName, bool checkFileSystem = true)
    {
        string key = logicalPluginName ?? string.Empty;
        if (_pluginDirectories.TryGetValue(key, out string existingDir))
        {
            if (checkFileSystem)
            {
                SafeOutputPath.EnsureNoReparsePointsUnderBase(_baseDir, existingDir);
            }

            return existingDir;
        }

        string safeSegment = SafeOutputPath.SanitizePathSegment(key);
        bool isExactMatch = string.Equals(safeSegment, key, StringComparison.Ordinal);

        string candidate = SafeOutputPath.EnsureWithinBaseDirectory(_baseDir, Path.Combine(_baseDir, safeSegment));
        int suffix = 2;
        while (_usedDirectories.Contains(candidate)
            || (!isExactMatch && _reservedExactDirPaths.Contains(candidate)))
        {
            string suffixed = SafeOutputPath.AppendCollisionSuffix(safeSegment, suffix++);
            candidate = SafeOutputPath.EnsureWithinBaseDirectory(_baseDir, Path.Combine(_baseDir, suffixed));
        }

        if (checkFileSystem)
        {
            SafeOutputPath.EnsureNoReparsePointsUnderBase(_baseDir, candidate);
        }

        _usedDirectories.Add(candidate);
        _pluginDirectories[key] = candidate;
        return candidate;
    }

    public string ResolveFile(string targetDir, string logicalFileBaseName, string extension, bool checkFileSystem = true)
    {
        string normalizedTargetDir = Path.GetFullPath(targetDir);
        string key = logicalFileBaseName ?? string.Empty;
        var resolutionKey = new FileResolutionKey(normalizedTargetDir, key, extension ?? string.Empty);
        if (_resolvedFiles.TryGetValue(resolutionKey, out string existingFile))
        {
            if (checkFileSystem)
            {
                SafeOutputPath.EnsureNoReparsePointsUnderBase(_baseDir, existingFile);
            }

            return existingFile;
        }

        string safeBase = SafeOutputPath.SanitizePathSegment(key);
        bool isExactMatch = string.Equals(safeBase, key, StringComparison.Ordinal);

        string candidate = SafeOutputPath.ResolveFile(normalizedTargetDir, safeBase, extension, checkFileSystem: false);
        SafeOutputPath.EnsureWithinBaseDirectory(_baseDir, candidate);

        int suffix = 2;
        while (_usedFiles.Contains(candidate)
            || (!isExactMatch && _reservedExactFilePaths.Contains(candidate)))
        {
            string suffixed = SafeOutputPath.AppendCollisionSuffix(safeBase, suffix++);
            candidate = SafeOutputPath.ResolveFile(normalizedTargetDir, suffixed, extension, checkFileSystem: false);
            SafeOutputPath.EnsureWithinBaseDirectory(_baseDir, candidate);
        }

        if (checkFileSystem)
        {
            SafeOutputPath.EnsureNoReparsePointsUnderBase(_baseDir, candidate);
        }

        _usedFiles.Add(candidate);
        _resolvedFiles[resolutionKey] = candidate;
        return candidate;
    }
}
