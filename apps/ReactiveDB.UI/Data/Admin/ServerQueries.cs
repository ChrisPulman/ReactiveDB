// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>The questions that administration asks a relational source, in its own dialect.</summary>
/// <param name="Server">One row about the server or file and the present connection.</param>
/// <param name="Tables">Tables, the largest first.</param>
/// <param name="Indexes">Indexes, the largest first.</param>
/// <param name="IndexParts">Indexes as schema, table, name, separated columns, unique, key, size and method, which <see cref="AdviseAsync"/> reads.</param>
/// <param name="Health">Rows of a metric, its value and its limit, which <see cref="HealthRules"/> judges.</param>
/// <param name="Settings">Settings with their value and meaning.</param>
internal sealed record ServerQueries(AdminQuery Server, AdminQuery Tables, AdminQuery Indexes, AdminQuery IndexParts, AdminQuery Health, AdminQuery Settings)
{
    /// <summary>Character that separates the columns of an index.</summary>
    internal const char Separator = '\u001F';

    /// <summary>Type of a MySQL index that finds words in all of its columns together.</summary>
    private const string FullText = "FULLTEXT";

    /// <summary>Type of a MySQL index that needs a value for each of its columns.</summary>
    private const string Hash = "HASH";

    /// <summary>Position of the index name.</summary>
    private const int NamePosition = 2;

    /// <summary>Position of the columns.</summary>
    private const int PartsPosition = 3;

    /// <summary>Position of the answer whether the index is unique.</summary>
    private const int UniquePosition = 4;

    /// <summary>Position of the answer whether the index belongs to a key.</summary>
    private const int KeyPosition = 5;

    /// <summary>Position of the size.</summary>
    private const int SizePosition = 6;

    /// <summary>Position of the type and condition.</summary>
    private const int MethodPosition = 7;

    /// <summary>Gets the query for the databases of the server, or null for a file.</summary>
    internal AdminQuery? Databases { get; init; }

    /// <summary>Gets the query for indexes that were never read, or null when the source does not count reads.</summary>
    internal AdminQuery? Unused { get; init; }

    /// <summary>Gets the query for the sessions of the server, or null for a file.</summary>
    internal AdminQuery? Sessions { get; init; }

    /// <summary>Gets the query for locks, or null when the source does not show them.</summary>
    internal AdminQuery? Locks { get; init; }

    /// <summary>Gets the query for the statements that needed the most time, or null when the source does not collect them.</summary>
    internal AdminQuery? Statements { get; init; }

    /// <summary>Gets the query for extensions or compiled features, or null when there are none.</summary>
    internal AdminQuery? Extensions { get; init; }

    /// <summary>Gets the query for accounts, or null for a file.</summary>
    internal AdminQuery? Accounts { get; init; }

    /// <summary>Gets the query for the rights of accounts, or null for a file.</summary>
    internal AdminQuery? Rights { get; init; }

    /// <summary>Gets the function that writes the statement that cancels the running statement of a session.</summary>
    internal Func<long, string>? CancelSql { get; init; }

    /// <summary>Gets the function that writes the statement that ends a session.</summary>
    internal Func<long, string>? EndSql { get; init; }

    /// <summary>Selects the queries of a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Its queries.</returns>
    internal static ServerQueries For(ProviderSession session)
    {
        if (session.Provider == ProviderDialect.Sqlite)
        {
            return SqliteQueries.All;
        }

        if (session.Provider == ProviderDialect.PostgreSql)
        {
            return PostgreSqlQueries.All;
        }

        if (session.Provider == ProviderDialect.SqlServer)
        {
            return SqlServerQueries.All;
        }

        return session.IsMariaDb ? MySqlQueries.MariaDb : MySqlQueries.MySql;
    }

    /// <summary>Reads the indexes and finds those that another one covers.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Superfluous indexes, the largest first.</returns>
    internal async Task<AdminTable> AdviseAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var table = await IndexParts.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        return IndexAdvice.Find(Array.ConvertAll(table.Rows, Read));
    }

    /// <summary>Looks for problems.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Remarks, the most important first.</returns>
    internal async Task<List<AdminFinding>> CheckAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var findings = HealthRules.Judge(await Health.ReadAsync(session, cancellationToken).ConfigureAwait(false));
        var advice = await AdviseAsync(session, cancellationToken).ConfigureAwait(false);
        if (advice.Rows.Length != 0)
        {
            findings.Add(NativeHealth.IndexFinding(advice.Rows.Length));
        }

        if (session.IsReadOnly)
        {
            findings.Add(new(FindingLevel.Note, "Opened for reading only", "Changes are refused until the source is opened again without this restriction."));
        }

        if (session.Provider == ProviderDialect.Sqlite && SqliteReports.CheckLog(SqliteReports.LogSize(session.Location)) is { } log)
        {
            findings.Add(log);
        }

        findings.Sort(static (left, right) => right.Level.CompareTo(left.Level));
        return findings;
    }

    /// <summary>Reads one index.</summary>
    /// <param name="row">Row of <see cref="IndexParts"/>.</param>
    /// <returns>The index.</returns>
    private static AdminIndex Read(object?[] row)
    {
        var method = CellText.Format(row[MethodPosition] ?? string.Empty);
        return new(
            CellText.Format(row[0] ?? string.Empty),
            CellText.Format(row[1]),
            CellText.Format(row[NamePosition] ?? string.Empty),
            CellText.Format(row[PartsPosition] ?? string.Empty).Split(Separator),
            AdminText.IsTrue(row[UniquePosition]),
            AdminText.IsTrue(row[KeyPosition])) { Bytes = AdminText.Number(row[SizePosition]) is { } size ? (long)size : null, Method = method, IsLookup = method is FullText or Hash };
    }
}
