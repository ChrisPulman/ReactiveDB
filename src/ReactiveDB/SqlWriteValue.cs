// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Recognizes fields that need a destination column or a transaction.</summary>
internal static class SqlWriteValue
{
    /// <summary>Placeholder resolved against the destination after name and position mapping.</summary>
    internal static readonly object Default = new();

    /// <summary>One complete counter call or a default keyword, excluding quoted text.</summary>
    private static readonly Regex Field = new(
        @"\A(?:DEFAULT\b|(?:NEXTVAL|CURRVAL)\s*\(\s*'\w+'\s*\))",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads a deferred value at the start of a field.</summary>
    /// <param name="text">Remaining SQL input.</param>
    /// <returns>Deferred field or null for ordinary input.</returns>
    internal static object? Read(ref ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || !char.IsAsciiLetter(text[0]))
        {
            return null;
        }

        var matches = Field.EnumerateMatches(text);
        if (!matches.MoveNext())
        {
            return null;
        }

        var token = text[..matches.Current.Length];
        text = text[token.Length..].TrimStart();
        var start = token.IndexOf('\'');
        return start < 0 ? Default : new SqlSequenceCall(token[(start + 1)..token.LastIndexOf('\'')].ToString(), char.ToUpperInvariant(token[0]) == 'C');
    }
}
