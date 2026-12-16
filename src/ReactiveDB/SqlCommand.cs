// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages a single SQL write through the database transaction boundary.</summary>
/// <param name="sql">Statement text.</param>
internal sealed class SqlCommand(string sql)
{
    /// <summary>Quoted literals remain intact when recognizing assignments and predicates.</summary>
    private const string Expression = "(?:[^';]|'(?:[^']|'')*')";

    /// <summary>Single-statement write grammar shared by in-memory and durable transactions.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:INSERT(?:\s+OR\s+(?<conflict>REPLACE|IGNORE))?\s+INTO\s+(?<table>\w+)"
        + @"(?:\s*\((?<names>\s*\w+(?:\s*,\s*\w+)*\s*)\)|\s+BY\s+(?<mode>NAME|POSITION))?\s+(?<input>" + Expression + "+?)"
        + @"(?:\s+ON\s+CONFLICT(?:\s*\((?<target>\s*\w+(?:\s*,\s*\w+)*\s*)\))?\s+DO\s+"
        + @"(?:(?<skip>NOTHING)|UPDATE\s+SET\s+(?<change>" + Expression + @"+?)(?:\s+WHERE\s+(?<condition>" + Expression + "+))?))?"
        + @"|(?:UPDATE\s+(?<table>\w+)\s+SET\s+(?<set>" + Expression + @"+?)|DELETE\s+FROM\s+(?<table>\w+))"
        + @"(?:\s+WHERE\s+(?<filter>" + Expression + "+))?"
        + @"|TRUNCATE(?:\s+TABLE)?\s+(?<table>\w+)|(?<drop>DROP)\s+TABLE\s+(?<table>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets the count from the staged statement.</summary>
    internal long Affected { get; private set; }

    /// <summary>Validates the entire command before opening a writable table.</summary>
    /// <param name="text">SQL statement.</param>
    /// <returns>Parsed write.</returns>
    /// <exception cref="FormatException">Unsupported or malformed statement.</exception>
    internal static Match Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var match = Statement.Match(text);
        return match.Success ? match : throw new FormatException("Expected one INSERT, UPDATE, DELETE, TRUNCATE or DROP TABLE statement.");
    }

    /// <summary>Runs the command in a database-owned transaction.</summary>
    /// <param name="transaction">Staging catalog.</param>
    /// <param name="token">Cancellation before commit.</param>
    /// <returns>Completion of the statement.</returns>
    internal async ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken token) =>
        Affected = await transaction.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
}
