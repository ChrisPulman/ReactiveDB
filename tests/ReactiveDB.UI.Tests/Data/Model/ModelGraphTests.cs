// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Checks the relations between tables.</summary>
public sealed class ModelGraphTests
{
    /// <summary>Referring table.</summary>
    private const string Child = "people";

    /// <summary>Referenced table.</summary>
    private const string Parent = "groups_of_people";

    /// <summary>Counts the rows of the referring table.</summary>
    private const string CountRows = "SELECT count(*) FROM people";

    /// <summary>Schema with one table.</summary>
    private const string Other = "other";

    /// <summary>Relations are found in every source, and a new one is stored.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RelationsAreStoredAndFound(string adapter) => ModelSources.RunAsync(adapter, ModelSources.Parents, static async (session, schema) =>
    {
        var graph = await ReadAsync(session, schema);
        await Assert.That(Describe(graph)).IsEqualTo("groups_of_people people :");
        await SchemaChange.RunAsync(session, Relate(session, graph), CancellationToken.None);
        graph = await ReadAsync(session, schema);
        await Assert.That(Describe(graph)).IsEqualTo("groups_of_people people : people>groups_of_people");
        var (from, to) = (Find(graph, Child), Find(graph, Parent));
        await Assert.That(string.Join(',', graph.Neighbors(to))).IsEqualTo($"{from}");
        await Assert.That(string.Join(',', graph.Around(from))).IsEqualTo("0,1");
        await Assert.That(await SessionReader.TextAsync(session, CountRows)).IsEqualTo("2");
    });

    /// <summary>A relation that the rows contradict is refused and changes nothing, and the source stays usable.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContradictedRelationIsRefused(string adapter) => ModelSources.RunAsync(adapter, $"{ModelSources.Parents}INSERT INTO people VALUES (3, 99, 'Eve');", static async (session, schema) =>
    {
        var graph = await ReadAsync(session, schema);
        await Assert.That(async () => await SchemaChange.RunAsync(session, Relate(session, graph), CancellationToken.None)).Throws<Exception>();
        await Assert.That(await SessionReader.TextAsync(session, CountRows)).IsEqualTo("3");
        await Assert.That((await ReadAsync(session, schema)).Links).IsEmpty();
    });

    /// <summary>The first tables of a large source are those with the most relations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RelatedTablesAreChosenFirst()
    {
        TableModel[] tables = [Create("a", Other), Create("b"), Create("c"), Create("d"), Create("e")];
        tables[^1] = tables[^1] with { ForeignKeys = [new(null, ["id"], tables[1].Item, ["id"]), new(null, ["id"], tables[^(1 + 1)].Item, ["id"])] };
        var graph = ModelGraph.Create(tables);
        await Assert.That(string.Join(',', graph.Choose(1))).IsEqualTo("4");
        await Assert.That(string.Join(',', graph.Choose(tables.Length - 1 - 1))).IsEqualTo("1,3,4");
        await Assert.That(string.Join(',', graph.Choose(int.MaxValue))).IsEqualTo("0,1,2,3,4");
        await Assert.That(string.Join(',', graph.Choose(int.MaxValue, Other))).IsEqualTo("0");
    }

    /// <summary>Creates a table with one column.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="schema">Schema name.</param>
    /// <returns>The table.</returns>
    private static TableModel Create(string name, string schema = "main") => new(new(CatalogKind.Table, name, schema), [new("id", "INTEGER", true)], [], [], [], []);

    /// <summary>Reads every table of a schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema of the test.</param>
    /// <returns>Tables and relations.</returns>
    private static async Task<ModelGraph> ReadAsync(IDataSession session, CatalogItem? schema) =>
        ModelGraph.Create(await session.Catalog!.DatabaseModelAsync(schema, null, CancellationToken.None));

    /// <summary>Writes a new relation between the two tables.</summary>
    /// <param name="session">Source.</param>
    /// <param name="graph">Tables.</param>
    /// <returns>Statements.</returns>
    private static IReadOnlyList<DesignStep> Relate(IDataSession session, ModelGraph graph)
    {
        var child = graph.Tables[Find(graph, Child)];
        ColumnModel[] columns = [.. child.Columns];
        foreach (ref var column in columns.AsSpan())
        {
            column = column with { Original = column.Name };
        }

        var relation = new ForeignKeyModel(null, ["group_id"], graph.Tables[Find(graph, Parent)].Item, ["id"]);
        return session.Dialect.Alter(child, child with { Columns = columns, ForeignKeys = [relation] });
    }

    /// <summary>Writes tables and relations as text.</summary>
    /// <param name="graph">Tables and relations.</param>
    /// <returns>Names of the tables, and the relations.</returns>
    private static string Describe(ModelGraph graph)
    {
        var text = new System.Text.StringBuilder();
        foreach (var table in graph.Tables)
        {
            _ = text.Append(table.Item.Name).Append(' ');
        }

        _ = text.Append(':');
        foreach (var link in graph.Links)
        {
            _ = text.Append(' ').Append(graph.Tables[link.From].Item.Name).Append('>').Append(graph.Tables[link.To].Item.Name);
        }

        return text.ToString();
    }

    /// <summary>Finds a table by its name.</summary>
    /// <param name="graph">Tables.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The position.</returns>
    private static int Find(ModelGraph graph, string name)
    {
        var index = 0;
        while (graph.Tables[index].Item.Name != name)
        {
            index++;
        }

        return index;
    }
}
