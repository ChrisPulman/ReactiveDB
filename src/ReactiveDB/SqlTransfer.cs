// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Recognizes SQL COPY, EXPORT DATABASE and IMPORT DATABASE statements.</summary>
internal static class SqlTransfer
{
    /// <summary>Single-quoted local path.</summary>
    private const string PathLiteral = "'(?<path>(?:[^']|'')*)'";

    /// <summary>Ordered path list, captured without capture history.</summary>
    private const string PathList = @"\[(?<paths>\s*'(?:[^']|'')*'(?:\s*,\s*'(?:[^']|'')*')*\s*)\]";

    /// <summary>Optional parenthesized option list.</summary>
    private const string Options = "(?:\\s*\\((?<options>(?:[^()'\"]|'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|\\((?:[^()\"]|\"(?:[^\"]|\"\")*\")*\\))*)\\))?";

    /// <summary>Direction capture.</summary>
    private const string DirectionGroup = "direction";

    /// <summary>Path list capture.</summary>
    private const string PathsGroup = "paths";

    /// <summary>Individual literals in a validated list.</summary>
    private static readonly Regex ListLiteral = new(
        "'(?<path>(?:[^']|'')*)'",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Statement prefixes handled by this grammar.</summary>
    private static readonly Regex Keyword = new(
        @"\A\s*(?:COPY|EXPORT\s+DATABASE|IMPORT\s+DATABASE)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Complete transfer grammar.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:COPY(?:\s+(?<table>\w+(?:\s*\.\s*\w+)*)(?:\s*\((?<columns>\s*\w+(?:\s*,\s*\w+)*\s*)\))?"
        + @"|\s*\((?<query>.+)\))\s+(?<direction>TO|FROM)\s+" + "(?:" + PathLiteral + "|" + PathList + ")" + Options
        + @"|(?<export>EXPORT)\s+DATABASE\s+" + PathLiteral + Options
        + @"|IMPORT\s+DATABASE\s+" + PathLiteral + @")\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline,
        TimeSpan.FromSeconds(1));

    /// <summary>Determines whether a statement starts with a transfer keyword.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <returns>Whether the transfer grammar owns the statement.</returns>
    /// <exception cref="TimeoutException">Transfer recognition exceeded its time limit.</exception>
    internal static bool Owns(string sql)
    {
        try
        {
            return Keyword.IsMatch(sql);
        }
        catch (RegexMatchTimeoutException)
        {
            throw Timeout();
        }
    }

    /// <summary>Determines whether a statement only reads the catalog, so it needs no commit.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether the statement is COPY TO or EXPORT DATABASE.</returns>
    internal static bool IsReadOnly(string sql)
    {
        var text = SqlComments.Normalize(sql);
        if (!Owns(text))
        {
            return false;
        }

        var match = MatchStatement(SqlQuotedNames.Lower(text));
        return match.Success && (match.Groups["export"].Success || match.Groups[DirectionGroup].ValueSpan.Equals("TO", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Parses a complete transfer statement.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <returns>Statement captures.</returns>
    /// <exception cref="FormatException">The statement is malformed.</exception>
    internal static GroupCollection Parse(string sql)
    {
        var match = MatchStatement(sql);
        if (!match.Success)
        {
            throw new FormatException(
                "Malformed transfer statement. Expected COPY table|(query) TO|FROM 'path' [(options)], EXPORT DATABASE 'directory' [(FORMAT ...)] or IMPORT DATABASE 'directory'.");
        }

        var groups = match.Groups;
        if (groups[PathsGroup].Success && !groups[DirectionGroup].ValueSpan.Equals("FROM", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Path lists are supported only by COPY FROM.");
        }

        return groups["query"].Success && groups[DirectionGroup].ValueSpan.Equals("FROM", StringComparison.OrdinalIgnoreCase)
            ? throw new FormatException("COPY FROM requires a target table, not a query.")
            : groups;
    }

    /// <summary>Reads the path literal without SQL quote escapes.</summary>
    /// <param name="groups">Statement captures.</param>
    /// <returns>Path text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string PathOf(GroupCollection groups) => groups["path"].Value.Replace("''", "'", StringComparison.Ordinal);

    /// <summary>Reads the ordered path literals without SQL quote escapes.</summary>
    /// <param name="groups">Statement captures.</param>
    /// <returns>The single path or all listed paths, preserving duplicates.</returns>
    /// <exception cref="TimeoutException">Transfer input recognition exceeded its time limit.</exception>
    internal static string[] PathsOf(GroupCollection groups)
    {
        if (!groups[PathsGroup].Success)
        {
            return [PathOf(groups)];
        }

        try
        {
            var matches = ListLiteral.Matches(groups[PathsGroup].Value);
            var paths = new string[matches.Count];
            for (var i = 0; i < paths.Length; i++)
            {
                paths[i] = PathOf(matches[i].Groups);
            }

            return paths;
        }
        catch (RegexMatchTimeoutException)
        {
            throw Timeout();
        }
    }

    /// <summary>Matches the transfer grammar without retaining sensitive input on timeout.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <returns>Grammar match.</returns>
    /// <exception cref="TimeoutException">Transfer recognition exceeded its time limit.</exception>
    private static Match MatchStatement(string sql)
    {
        try
        {
            return Statement.Match(sql);
        }
        catch (RegexMatchTimeoutException)
        {
            throw Timeout();
        }
    }

    /// <summary>Creates a timeout failure without its original SQL input.</summary>
    /// <returns>The sanitized timeout failure.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TimeoutException Timeout() => new("SQL transfer recognition timed out.");
}
