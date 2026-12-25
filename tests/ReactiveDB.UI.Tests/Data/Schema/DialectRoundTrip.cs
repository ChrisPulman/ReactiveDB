// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs changes in a database and compares the catalog with the requested definition.</summary>
internal static class DialectRoundTrip
{
    /// <summary>Runs every change that a source supports, each on new tables.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Number of changes that were carried out, and the failures or an empty string.</returns>
    internal static async Task<(int Count, string Failures)> RunAllAsync(DialectEngine engine)
    {
        var count = 0;
        var failures = new StringBuilder();
        foreach (var change in DialectCases.All)
        {
            await DialectServer.OpenAsync(engine, async source => count += await RecordAsync(failures, source, change) ? 1 : 0);
        }

        return (count, failures.ToString());
    }

    /// <summary>Runs one change on new tables.</summary>
    /// <param name="source">Empty database.</param>
    /// <param name="change">Change.</param>
    /// <returns>Differences, or an empty string.</returns>
    internal static async Task<string> RunAsync(DialectSource source, DialectCase change)
    {
        var tables = DialectTables.Create(source);
        foreach (var table in tables)
        {
            await source.RunAsync(source.Dialect.Create(table));
        }

        await source.Run(DialectTables.Rows(source));
        var differences = new StringBuilder();
        var stored = (await ReadAsync(source, tables, change.Table))!;
        Compare(differences, "created", DialectDescription.Describe(source, Find(tables, change.Table)), DialectDescription.Describe(source, stored));
        var after = change.Change(DialectEdit.Start(stored), source);
        var steps = source.Dialect.Alter(stored, after);
        await source.RunAsync(steps);
        var expected = SqlList.Map(tables, table => table.Item.Name == change.Table ? after : table);
        if (await ReadAsync(source, expected, after.Item.Name) is not { } read)
        {
            return $"{after.Item.Name} does not exist";
        }

        Compare(differences, "changed", DialectDescription.Describe(source, after), DialectDescription.Describe(source, read));
        Compare(differences, "second change", string.Empty, source.Dialect.Script(source.Dialect.Alter(read, DialectEdit.Start(read))));
        Compare(differences, "steps", bool.TrueString, (steps.Count != 0).ToString());
        await CompareRowsAsync(differences, source, change, after);
        foreach (var table in expected)
        {
            if (table.Item.Name == after.Item.Name)
            {
                continue;
            }

            var actual = (await source.Read(table.Item))!;
            Compare(differences, table.Item.Name, DialectDescription.References(source, DialectDescription.Follow(table, change, after)), DialectDescription.References(source, actual));
        }

        return differences.ToString();
    }

    /// <summary>Runs one change and records its failure.</summary>
    /// <param name="failures">Destination.</param>
    /// <param name="source">Empty database.</param>
    /// <param name="change">Change.</param>
    /// <returns>Whether the source supports the change.</returns>
    private static async Task<bool> RecordAsync(StringBuilder failures, DialectSource source, DialectCase change)
    {
        if ((source.Dialect.Features & change.Needs) != change.Needs)
        {
            return false;
        }

        try
        {
            var differences = await RunAsync(source, change);
            if (differences.Length != 0)
            {
                _ = failures.Append("\n\n### ").Append(change).Append(differences);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or FormatException)
        {
            _ = failures.Append("\n\n### ").Append(change).Append('\n').Append(exception.Message);
        }

        return true;
    }

    /// <summary>Compares the values that must survive.</summary>
    /// <param name="differences">Destination.</param>
    /// <param name="source">Source.</param>
    /// <param name="change">Change.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Completion.</returns>
    private static async Task CompareRowsAsync(StringBuilder differences, DialectSource source, DialectCase change, TableModel after)
    {
        var rows = await source.Query($"SELECT {change.Keeps} FROM {source.Dialect.Relation(after.Item)} ORDER BY 1");
        var values = rows.ConvertAll(static row => Convert.ToString(row[0], CultureInfo.InvariantCulture));
        Compare(differences, "rows", DialectTables.Values(change), string.Join(',', values));
    }

    /// <summary>Reads a table together with every table that refers to it directly or through others.</summary>
    /// <param name="source">Source.</param>
    /// <param name="tables">All tables.</param>
    /// <param name="name">Table to read.</param>
    /// <returns>The definition, or null when it does not exist.</returns>
    private static async Task<TableModel?> ReadAsync(DialectSource source, IReadOnlyList<TableModel> tables, string name)
    {
        TableModel? result = null;
        var others = new List<TableModel>();
        foreach (var table in tables)
        {
            var read = await source.Read(table.Item);
            if (table.Item.Name == name)
            {
                result = read;
            }
            else if (read is not null)
            {
                others.Add(read);
            }
        }

        var found = new HashSet<string> { name };
        var referencing = new List<TableModel>();
        var count = -1;
        while (count != referencing.Count)
        {
            count = referencing.Count;
            foreach (var table in others)
            {
                if (RefersToAny(table, found) && found.Add(table.Item.Name))
                {
                    referencing.Add(table);
                }
            }
        }

        return result is null ? null : result with { ReferencedBy = referencing };
    }

    /// <summary>Reports whether a table refers to one of several tables.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="names">Table names.</param>
    /// <returns>Whether a reference exists.</returns>
    private static bool RefersToAny(TableModel table, HashSet<string> names)
    {
        foreach (var key in table.ForeignKeys)
        {
            if (names.Contains(key.Target.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds a definition by name.</summary>
    /// <param name="tables">Definitions.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel Find(IReadOnlyList<TableModel> tables, string name) => tables[SqlList.IndexOf(SqlList.Map(tables, static table => table.Item.Name), name, StringComparer.Ordinal)];

    /// <summary>Records a difference.</summary>
    /// <param name="differences">Destination.</param>
    /// <param name="subject">What was compared.</param>
    /// <param name="expected">Expected text.</param>
    /// <param name="actual">Actual text.</param>
    private static void Compare(StringBuilder differences, string subject, string expected, string actual)
    {
        if (expected != actual)
        {
            _ = differences.Append('\n').Append(subject).Append("\nexpected:\n").Append(expected).Append("\nactual:\n").Append(actual);
        }
    }
}
