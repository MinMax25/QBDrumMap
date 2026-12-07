using System.Text.RegularExpressions;

namespace QBDrumMap.Extensions;

public static class StringExtensions
{
    #region Methods

    #region General

    public static bool Like(this string target, string pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return true;
        }

        if (target == null)
        {
            target = string.Empty;
        }

        string regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";

        return Regex.IsMatch(target, regexPattern, RegexOptions.IgnoreCase);
    }

    #endregion

    #endregion
}
