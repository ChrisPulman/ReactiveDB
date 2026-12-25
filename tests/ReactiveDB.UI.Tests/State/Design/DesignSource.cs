// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Sources whose tables tests change.</summary>
public static class DesignSource
{
    /// <summary>Name of the ReactiveDB source.</summary>
    internal const string Native = "ReactiveDB";

    /// <summary>Lists ReactiveDB, SQLite and the servers that have a connection string.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> All()
    {
        yield return Native;
        foreach (var adapter in Servers.All())
        {
            yield return adapter;
        }
    }

    /// <summary>Opens an empty source, uses it and removes it.</summary>
    /// <param name="name">Source name.</param>
    /// <param name="use">Uses the session and the schema for new tables.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task OpenAsync(string name, Func<IDataSession, string?, Task> use)
    {
        if (name is Native)
        {
            await using var memory = new NativeSession(NativeStore.CreateMemory(null), "memory", "memory");
            await use(memory, "main");
            return;
        }

        await using var scope = await Servers.OpenAsync(name);
        await use(scope.Session, scope.Schema);
    }

    /// <summary>Starts a new table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The design with one numbered key column.</returns>
    internal static TableDesign Start(IDataSession session, string? schema, string name)
    {
        var item = new CatalogItem(CatalogKind.Table, name, schema);
        return new(session.Dialect, null, NewTable.Create(session.Dialect, item));
    }

    /// <summary>Adds a column at the end.</summary>
    /// <param name="design">Design.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Position of the column.</returns>
    internal static int Add(TableDesign design, string name)
    {
        var index = design.Current.Columns.Count;
        design.Edit(null, table => DesignEdits.AddColumn(table, index, design.Dialect.Types));
        design.Edit(null, table => DesignEdits.Rename(table, index, name, design.Dialect));
        return index;
    }

    /// <summary>Writes and runs the steps of a design.</summary>
    /// <param name="session">Source.</param>
    /// <param name="design">Design.</param>
    /// <returns>The steps.</returns>
    internal static async Task<IReadOnlyList<DesignStep>> RunAsync(IDataSession session, TableDesign design)
    {
        var steps = DesignSteps.Write(design.Dialect, design.Stored, design.Current, []);
        await DesignRun.RunAsync(session, steps, null, CancellationToken.None);
        return steps;
    }

    /// <summary>Reads one value.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The value as text.</returns>
    internal static async Task<string?> ValueAsync(IDataSession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, CancellationToken.None);
        string? value = null;
        await foreach (var row in result.Rows!.Rows)
        {
            value ??= Convert.ToString(row[0], System.Globalization.CultureInfo.InvariantCulture);
        }

        return value;
    }
}
