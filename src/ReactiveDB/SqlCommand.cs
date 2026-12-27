// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages a single SQL write through the database transaction boundary.</summary>
/// <param name="sql">Statement text.</param>
/// <param name="output">Optional destination for projected rows.</param>
internal sealed class SqlCommand(string sql, List<IReadOnlyDictionary<string, object?>>? output = null)
{
    /// <summary>Capture containing the destination name.</summary>
    internal const string TableGroup = "table";

    /// <summary>Quoted literals remain intact when recognizing assignments and predicates.</summary>
    private const string Expression = "(?:[^';]|'(?:[^']|'')*')";

    /// <summary>Writable relation with an optional correlation name.</summary>
    private const string Destination = @"(?<table>\w+)(?:\s+(?:AS\s+)?(?<alias>\w+))??";

    /// <summary>Statements that can project the affected rows.</summary>
    private const string Mutation =
        @"(?:INSERT(?:\s+OR\s+(?<conflict>REPLACE|IGNORE))?\s+INTO\s+(?<table>\w+)(?:\s+AS\s+(?<alias>\w+))?"
        + @"(?:\s*\((?<names>\s*\w+(?:\s*,\s*\w+)*\s*)\)|\s+BY\s+(?<mode>NAME|POSITION))?\s+(?<input>(?<defaultRow>DEFAULT\s+VALUES)|" + Expression + "+?)"
        + @"(?:\s+ON\s+CONFLICT(?:\s*\((?<target>\s*\w+(?:\s*,\s*\w+)*\s*)\))?\s+DO\s+"
        + @"(?:(?<skip>NOTHING)|UPDATE\s+SET\s+(?<change>" + Expression + @"+?)(?:\s+WHERE\s+(?<condition>" + Expression + "+?))?))?"
        + @"|MERGE\s+INTO\s+" + Destination + @"\s+USING\s+(?<merge>" + Expression + "+?)"
        + @"|UPDATE\s+" + Destination + @"\s+SET\s+(?<set>" + Expression + "+?)"
        + @"|DELETE\s+FROM\s+(?:" + Destination + @"(?:\s+USING\s+(?<using>" + Expression + @"+?)|\s+WHERE\s+(?<filter>" + Expression + "+?))"
        + @"|(?<table>\w+)(?:\s+(?:AS\s+)?(?<alias>\w+))?))";

    /// <summary>Shared table and view removal options.</summary>
    private const string DropTarget = @"\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)(?:\s+(?:(?<cascade>CASCADE)|RESTRICT))?";

    /// <summary>Read-only catalog definitions with optional column lists.</summary>
    private const string ViewStatement =
        @"(?<create>CREATE)\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?<view>VIEW)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<table>\w+)"
        + @"(?:\s*\(\s*(?<labels>\w+(?:\s*,\s*\w+)*)\s*\))?\s+AS\s+(?<query>" + Expression + "+)"
        + @"|(?<drop>DROP)\s+(?<view>VIEW)" + DropTarget
        + @"|ALTER\s+(?<view>VIEW)\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)\s+RENAME\s+TO\s+(?<destination>\w+)";

    /// <summary>Named integer counters.</summary>
    private const string SequenceStatement =
        @"CREATE\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?<sequence>SEQUENCE)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<table>\w+)(?<options>(?:\s+[^;]*)?)"
        + @"|(?<drop>DROP)\s+(?<sequence>SEQUENCE)\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)";

    /// <summary>Standalone indexes over one or more named columns.</summary>
    private const string IndexStatement =
        @"CREATE\s+(?:(?<unique>UNIQUE)\s+)?INDEX\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<index>\w+)\s+ON\s+(?<table>\w+)"
        + @"\s*\(\s*(?<fields>\w+(?:\s*\(\s*\w+\s*\))?(?:\s*,\s*\w+(?:\s*\(\s*\w+\s*\))?)*)\s*\)"
        + @"(?:\s+WHERE\s+(?<guardColumn>\w+)(?:\s+IS\s+(?<guardNot>NOT\s+)?NULL|\s*=\s*(?<guardInteger>[+-]?[0-9]+)))?|DROP\s+INDEX\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<index>\w+)";

    /// <summary>Schema alteration with an isolated action parser.</summary>
    private const string Alteration = @"ALTER\s+TABLE\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<table>\w+)\s+(?<alter>" + Expression + "+?)";

    /// <summary>Single-statement write grammar shared by in-memory and durable transactions.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:(?<mutation>" + Mutation + ")|" + IndexStatement + "|" + Alteration + "|" + ViewStatement + "|" + SequenceStatement
        + @"|TRUNCATE(?:\s+TABLE)?\s+(?<table>\w+)|(?<drop>DROP)\s+TABLE" + DropTarget + @")\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Require the trailing projection so a source expression cannot consume it.</summary>
    private static readonly Regex Projected = new(
        @"\A\s*(?<mutation>" + Mutation + @")\s+RETURNING\s+(?<output>" + Expression + @"+)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Finds the word after an insertion target. It is an alias when it cannot start the input.</summary>
    private static readonly Regex Inserted = new(
        @"\A\s*INSERT(?:\s+OR\s+(?:REPLACE|IGNORE))?\s+INTO\s+\w+\s+(?<alias>\w+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Words that can follow an insertion target without being its alias.</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> InputWords = System.Collections.Frozen.FrozenSet.ToFrozenSet(
        [
            "AS", "BY", "CALL", "DEFAULT", "DESC", "DESCRIBE", "EXECUTE", "EXPLAIN", "FROM", "PIVOT", "PIVOT_WIDER", "PRAGMA", "SELECT", "SHOW", "SUMMARIZE", "TABLE",
            "UNPIVOT", "VALUES", "WITH",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the count from the staged statement.</summary>
    internal long Affected { get; private set; }

    /// <summary>Validates the entire command before opening a writable table.</summary>
    /// <param name="text">SQL statement.</param>
    /// <param name="returning">Require a result projection.</param>
    /// <returns>Parsed write.</returns>
    /// <exception cref="FormatException">Unsupported or malformed statement.</exception>
    /// <exception cref="NotSupportedException">A known interchange or attachment statement is not available.</exception>
    internal static Match Parse(string text, bool returning)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = NameAlias(SqlComments.Normalize(text).TrimEnd());
        var match = (returning ? Projected : Statement).Match(text);
        SqlNesting.ValidateAliases(match);
        ValidateDelete(match);
        return match.Success ? match : throw SqlInterchangeRejection.Statement(text);
    }

    /// <summary>Runs the command in a database-owned transaction.</summary>
    /// <param name="transaction">Staging catalog.</param>
    /// <param name="token">Cancellation before commit.</param>
    /// <returns>Completion of the statement.</returns>
    internal async ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken token) =>
        Affected = await transaction.ExecuteCoreAsync(SqlComments.Blank(sql), output, token).ConfigureAwait(false);

    /// <summary>Rejects a misspelled WHERE or USING at the end of a DELETE. As an alias it would remove every row.</summary>
    /// <param name="match">Parsed statement.</param>
    /// <exception cref="FormatException">The alias has the letters of a clause keyword.</exception>
    private static void ValidateDelete(Match match)
    {
        if (match.Groups["filter"].Success || match.Groups["using"].Success || !match.Groups["mutation"].ValueSpan.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var letters = match.Groups["alias"].Value.ToUpperInvariant().ToCharArray();
        Array.Sort(letters);
        if (letters.AsSpan() is "EEHRW" or "GINSU")
        {
            throw new FormatException("Expected WHERE or USING after the DELETE target.");
        }
    }

    /// <summary>Writes the optional AS before an insertion alias, so the alias cannot be read as part of the input.</summary>
    /// <param name="text">Normalized statement.</param>
    /// <returns>Statement with an explicit alias, or the same text.</returns>
    private static string NameAlias(string text)
    {
        var alias = Inserted.Match(text).Groups["alias"];
        return alias.Success && !InputWords.Contains(alias.Value) ? text.Insert(alias.Index, "AS ") : text;
    }
}
