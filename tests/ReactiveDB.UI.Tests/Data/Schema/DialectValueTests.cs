// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks literals and offered types on real databases.</summary>
public sealed class DialectValueTests
{
    /// <summary>Table of the tests.</summary>
    private const string Table = "samples";

    /// <summary>Key column.</summary>
    private const string Key = "id";

    /// <summary>Stored values are equal to the written ones, and a filter finds them.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LiteralsKeepValues(DialectEngine engine) => DialectServer.OpenAsync(engine, async source =>
    {
        var values = DialectValues.For(engine);
        var table = Create(source, SqlList.Map(values, static value => value.Type));
        await source.RunAsync(source.Dialect.Create(table));
        var literals = string.Join(SqlList.Comma, SqlList.Map(values, value => source.Dialect.Literal(value.Value, value.Type)));
        await source.Run($"INSERT INTO {source.Dialect.Relation(table.Item)} VALUES (1, {literals})");
        var row = (await source.Query(source.Dialect.Select(new(table, [], []))))[0];
        for (var index = 0; index < values.Count; index++)
        {
            var (type, value) = values[index];
            await Assert.That($"{type} {source.Dialect.Literal(row[index + 1], type)}").IsEqualTo($"{type} {source.Dialect.Literal(value, type)}");
            var query = new TableQuery(table, [new(table.Columns[index + 1], FilterOperator.Equal, [row[index + 1]])], []);
            await Assert.That($"{type} {await source.ValueAsync(source.Dialect.Count(query))}").IsEqualTo($"{type} 1");
        }
    });

    /// <summary>Every type that a form offers creates a column, and the catalog spelling of the type is no change.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OfferedTypesCreateColumns(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var table = Create(source, source.Dialect.Types);
        await source.RunAsync(source.Dialect.Create(table));
        var stored = (await source.Read(table.Item))!;
        var edited = stored with { Columns = SqlList.Map(stored.Columns, column => column with { Type = Offered(table, column), Original = column.Name }) };
        await Assert.That(source.Dialect.Script(source.Dialect.Alter(stored, edited))).IsEmpty();
    });

    /// <summary>Lists and structures of the ReactiveDB engine have literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedValuesHaveLiterals() => DialectServer.OpenAsync(DialectEngine.Native, static async source =>
    {
        const string sql = "SELECT CAST('1234567890123456789012345678.0123456789' AS DECIMAL(38,10)), [1, NULL, 3], "
            + "{'name': 'it''s', 'value': 1.5::DOUBLE}, MAP {'a': 'b'}, [['x'], []], NULL::INTEGER[]";
        string[] types = ["DECIMAL(38,10)", "INTEGER[]", "STRUCT(name VARCHAR, value DOUBLE)", "MAP(VARCHAR, VARCHAR)", "VARCHAR[][]", "INTEGER[]"];
        var first = (await source.Query(sql))[0];
        var literals = new string[types.Length];
        for (var index = 0; index < types.Length; index++)
        {
            literals[index] = source.Dialect.Literal(first[index], types[index]);
        }

        var second = (await source.Query($"SELECT {string.Join(SqlList.Comma, literals)}"))[0];
        for (var index = 0; index < types.Length; index++)
        {
            await Assert.That(source.Dialect.Literal(second[index], types[index])).IsEqualTo(literals[index]);
        }
    });

    /// <summary>Defines a table with a key and one column for each type.</summary>
    /// <param name="source">Source.</param>
    /// <param name="types">Types.</param>
    /// <returns>The definition.</returns>
    private static TableModel Create(DialectSource source, IReadOnlyList<string> types)
    {
        var columns = new List<ColumnModel> { new(Key, source.Integer, true) };
        foreach (var type in types)
        {
            columns.Add(new($"c{columns.Count}", type));
        }

        return new(source.Table(Table), columns, [new("pk_samples", true, [Key])], [], [], []);
    }

    /// <summary>Selects the offered spelling of a type. MariaDB stores documents in another type, which its catalog reports instead.</summary>
    /// <param name="table">Requested definition.</param>
    /// <param name="column">Stored column.</param>
    /// <returns>The type.</returns>
    private static string Offered(TableModel table, ColumnModel column) =>
        table.Column(column.Name) is { } requested && !(requested.Type is "json" && column.Type is "longtext") ? requested.Type : column.Type;
}
