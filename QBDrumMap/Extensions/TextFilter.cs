#nullable enable

namespace QBDrumMap.Extensions;

internal static class TextFilter
{
    public static bool IsActive(string? query) => !string.IsNullOrWhiteSpace(query);

    public static bool Matches(string? value, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        value ??= string.Empty;
        if (!query.Contains('*'))
        {
            return value.Contains(query, StringComparison.OrdinalIgnoreCase);
        }

        var segments = query.Split('*');
        // Like anchors the whole pattern and its final anchor also accepts a trailing LF.
        return MatchesWildcard(value, segments)
            || (value.EndsWith('\n') && MatchesWildcard(value.AsSpan(0, value.Length - 1), segments));
    }

    private static bool MatchesWildcard(ReadOnlySpan<char> value, string[] segments)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        var prefix = segments[0];
        var suffix = segments[^1];

        if (value.Length < prefix.Length + suffix.Length
            || !value.StartsWith(prefix, comparison) || !value.EndsWith(suffix, comparison))
        {
            return false;
        }

        value = value.Slice(prefix.Length, value.Length - prefix.Length - suffix.Length);
        for (int i = 1; i < segments.Length - 1; i++)
        {
            var segment = segments[i];
            int position = value.IndexOf(segment, comparison);
            // The wildcard consumes any number of characters except LF, as in the regex used by Like.
            if (position < 0 || value[..position].Contains('\n'))
            {
                return false;
            }

            value = value[(position + segment.Length)..];
        }

        return !value.Contains('\n');
    }
}
