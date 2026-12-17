// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Quotes text for use as a literal regular expression.</summary>
internal static class SqlRegexEscape
{
    /// <summary>Escapes ASCII punctuation and control characters.</summary>
    /// <param name="text">Literal input.</param>
    /// <returns>Quoted pattern.</returns>
    internal static string Escape(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c == '\0')
            {
                _ = result.Append(@"\x00");
            }
            else if (char.IsAscii(c) && !char.IsAsciiLetterOrDigit(c) && c != '_')
            {
                _ = result.Append('\\').Append(c);
            }
            else
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }
}
