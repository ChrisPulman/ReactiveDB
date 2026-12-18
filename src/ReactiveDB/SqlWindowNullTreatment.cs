// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parses null handling suffixes for value windows.</summary>
internal static class SqlWindowNullTreatment
{
    /// <summary>Finds a trailing whitespace-delimited null modifier.</summary>
    /// <param name="arguments">Function arguments.</param>
    /// <param name="ignore">Whether nulls are skipped.</param>
    /// <returns>Start of preceding whitespace, or minus one.</returns>
    internal static int Parse(ReadOnlySpan<char> arguments, out bool ignore)
    {
        ignore = false;
        if (!arguments.EndsWith("NULLS", StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        var end = arguments.Length - "NULLS".Length;
        var modeEnd = end;
        while (modeEnd > 0 && char.IsWhiteSpace(arguments[modeEnd - 1]))
        {
            modeEnd--;
        }

        if (modeEnd == end)
        {
            return -1;
        }

        var start = modeEnd;
        while (start > 0 && !char.IsWhiteSpace(arguments[start - 1]))
        {
            start--;
        }

        var mode = arguments[start..modeEnd];
        ignore = mode.Equals("IGNORE", StringComparison.OrdinalIgnoreCase);
        return start == 0 || (!ignore && !mode.Equals("RESPECT", StringComparison.OrdinalIgnoreCase))
            ? -1
            : arguments[..start].TrimEnd().Length;
    }
}
