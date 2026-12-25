// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks filters, search, order and pages on real databases.</summary>
public sealed class DialectRowTests
{
    /// <summary>Rows of the test table.</summary>
    private const int Rows = 6;

    /// <summary>Rows of one page.</summary>
    private const int Page = 2;

    /// <summary>Filters and the keys of the rows that they accept.</summary>
    private static readonly (string Column, FilterOperator Operator, object?[] Values, string Expected)[] Filters =
    [
        (DialectItems.Id, FilterOperator.Equal, [5], "5"),
        (DialectItems.Id, FilterOperator.Greater, [4L], "5,6"),
        (DialectItems.Id, FilterOperator.OneOf, [6, 1], "1,6"),
        (DialectItems.Name, FilterOperator.Equal, ["O'Brien"], "3"),
        (DialectItems.Name, FilterOperator.Equal, [@"Back\slash"], "5"),
        (DialectItems.Name, FilterOperator.Equal, [null], "4"),
        (DialectItems.Name, FilterOperator.NotEqual, [DialectItems.Second], "1,3,4,5,6"),
        (DialectItems.Name, FilterOperator.NotEqual, [null], "1,2,3,5,6"),
        (DialectItems.Name, FilterOperator.Contains, ["ANN"], "1,2"),
        (DialectItems.Name, FilterOperator.Contains, ["0%"], "1"),
        (DialectItems.Name, FilterOperator.Contains, ["_"], "2"),
        (DialectItems.Name, FilterOperator.Contains, ["\\"], "5"),
        (DialectItems.Name, FilterOperator.Contains, ["[x]"], "6"),
        (DialectItems.Name, FilterOperator.Contains, ["!"], "6"),
        (DialectItems.Name, FilterOperator.StartsWith, ["o'"], "3"),
        (DialectItems.Name, FilterOperator.EndsWith, ["slash"], "5"),
        (DialectItems.Name, FilterOperator.IsEmpty, [], "4"),
        (DialectItems.Name, FilterOperator.IsNotEmpty, [], "1,2,3,5,6"),
        (DialectItems.Name, FilterOperator.IsEmpty, [DialectItems.Second], "2,4"),
        (DialectItems.Name, FilterOperator.IsNotEmpty, [DialectItems.Second], "1,3,5,6"),
        (DialectItems.Name, FilterOperator.OneOf, [DialectItems.Second, null], "2,4"),
        (DialectItems.Name, FilterOperator.OneOf, [], string.Empty),
        (DialectItems.Amount, FilterOperator.Equal, [DialectItems.Shared], "2,4"),
        (DialectItems.Amount, FilterOperator.Less, [0], "6"),
        (DialectItems.Amount, FilterOperator.LessOrEqual, [1.5M], "1,6"),
        (DialectItems.Amount, FilterOperator.GreaterOrEqual, [DialectItems.Shared], "2,4,5"),
        (DialectItems.Amount, FilterOperator.Between, [1, DialectItems.Shared], "1,2,4"),
        (DialectItems.Amount, FilterOperator.Between, [null, DialectItems.Shared], "1,2,4,6"),
        (DialectItems.Amount, FilterOperator.Contains, ["2.5"], "2,4"),
        (DialectItems.Created, FilterOperator.Equal, [DialectItems.First], "1"),
        (DialectItems.Created, FilterOperator.Less, [DialectItems.First.AddDays(Page)], "1,2"),
        (DialectItems.Created, FilterOperator.Contains, ["2024-02-29"], "3"),
        (DialectItems.Flag, FilterOperator.Equal, [true], "1,4,6"),
        (DialectItems.Flag, FilterOperator.NotEqual, [true], "2,3,5"),
    ];

    /// <summary>Every filter accepts exactly its rows, and the count agrees.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersAcceptTheirRows(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var table = await DialectItems.OpenAsync(source);
        foreach (var (column, comparison, values, expected) in Filters)
        {
            var query = new TableQuery(table, [new(table.Column(column)!, comparison, values)], [new(DialectItems.Id, false)]);
            var name = $"{column} {comparison} {string.Join(',', values)}: ";
            await Assert.That(name + await DialectItems.ReadAsync(source, query)).IsEqualTo(name + expected);
            var count = expected.Length == 0 ? 0 : expected.Split(',').Length;
            await Assert.That(await source.ValueAsync(source.Dialect.Count(query))).IsEqualTo(count.ToString(CultureInfo.InvariantCulture));
        }
    });

    /// <summary>Several filters and a search have to hold together.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConditionsHoldTogether(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var table = await DialectItems.OpenAsync(source);
        var amount = new ColumnFilter(table.Column(DialectItems.Amount)!, FilterOperator.Equal, [DialectItems.Shared]);
        var name = new ColumnFilter(table.Column(DialectItems.Name)!, FilterOperator.IsNotEmpty, []);
        IReadOnlyList<SortColumn> order = [new(DialectItems.Id, false)];
        await Assert.That(await DialectItems.ReadAsync(source, new(table, [amount, name], order))).IsEqualTo("2");
        await Assert.That(await DialectItems.ReadAsync(source, new(table, [], order, "ZO"))).IsEqualTo("6");
        await Assert.That(await DialectItems.ReadAsync(source, new(table, [], order, "2.5"))).IsEqualTo("2,4");
        await Assert.That(await DialectItems.ReadAsync(source, new(table, [name], order, "2.5"))).IsEqualTo("2");
        await Assert.That(await DialectItems.ReadAsync(source, new(table, [], order, "%"))).IsEqualTo("1");
    });

    /// <summary>Pages of an order with equal values show every row once.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PagesShowEveryRowOnce(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var table = await DialectItems.OpenAsync(source);
        foreach (var definition in (TableModel[])[table, table with { Keys = [] }])
        {
            foreach (var sort in (SortColumn[][])[[], [new(DialectItems.Flag, false)], [new(DialectItems.Amount, true), new(DialectItems.Flag, false)]])
            {
                var query = new TableQuery(definition, [], sort);
                var pages = new List<string>();
                for (var offset = 0; offset < Rows; offset += Page)
                {
                    pages.Add(await DialectItems.ReadAsync(source, query, offset, Page));
                }

                await Assert.That(string.Join(',', pages)).IsEqualTo(await DialectItems.ReadAsync(source, query, 0, Rows));
                await Assert.That((await DialectItems.ReadAsync(source, query, Rows - 1)).Length).IsEqualTo(1);
                var keys = string.Join(',', pages).Split(',');
                Array.Sort(keys, StringComparer.Ordinal);
                await Assert.That(string.Join(',', keys)).IsEqualTo("1,2,3,4,5,6");
            }
        }
    });

    /// <summary>Equality on an indexed column reads the index, also beside a condition that no index answers.</summary>
    /// <param name="engine">Engine.</param>
    /// <param name="explain">Start of a statement that describes a read.</param>
    /// <param name="mark">Text that appears only when an index is read.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native, "EXPLAIN ", " index")]
    [Arguments(DialectEngine.Sqlite, "EXPLAIN QUERY PLAN ", "SEARCH ")]
    [Arguments(DialectEngine.PostgreSql, "SET enable_seqscan = off; EXPLAIN ", "Index Cond")]
    [Arguments(DialectEngine.MySql, "EXPLAIN FORMAT=JSON ", "\"key\":")]
    [Arguments(DialectEngine.SqlServer, "", "")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersUseIndexes(DialectEngine engine, string explain, string mark) => DialectServer.OpenAsync(engine, async source =>
    {
        var table = await DialectItems.OpenAsync(source);
        var range = new ColumnFilter(table.Column(DialectItems.Created)!, FilterOperator.Greater, [DialectItems.First]);
        foreach (var (column, value) in ((string, object)[])[(DialectItems.Id, Page), (DialectItems.Name, DialectItems.Second), (DialectItems.Amount, DialectItems.Shared)])
        {
            var equality = new ColumnFilter(table.Column(column)!, FilterOperator.Equal, [value]);
            foreach (var filters in (ColumnFilter[][])[[equality], [range, equality]])
            {
                var select = source.Dialect.Select(new(table, filters, []));
                if (engine is DialectEngine.SqlServer)
                {
                    // The server refuses the hint when no index can be searched.
                    await Assert.That(await source.Query($"{select} OPTION (TABLE HINT({source.Dialect.Relation(table.Item)}, FORCESEEK))")).IsNotNull();
                    continue;
                }

                var plan = await source.Query(explain + select);
                await Assert.That(string.Join('\n', plan.ConvertAll(static row => string.Join(' ', row)))).Contains(mark);
            }
        }
    });
}
