// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>A table with text that needs care in patterns and literals.</summary>
internal static class DialectItems
{
    /// <summary>Key column.</summary>
    internal const string Id = "id";

    /// <summary>Text column.</summary>
    internal const string Name = "name";

    /// <summary>Decimal column.</summary>
    internal const string Amount = "amount";

    /// <summary>Column of dates with a time.</summary>
    internal const string Created = "created";

    /// <summary>Column of truth values, whose name is a keyword.</summary>
    internal const string Flag = "check";

    /// <summary>Text of the second row.</summary>
    internal const string Second = "ann_b";

    /// <summary>Amount of two rows.</summary>
    internal const decimal Shared = 2.5M;

    /// <summary>Amount of the first row.</summary>
    private const decimal Low = 1.5M;

    /// <summary>Largest amount.</summary>
    private const decimal High = 10M;

    /// <summary>Length of the text.</summary>
    private const int Length = 40;

    /// <summary>Gets the time of the first row. Every following row is one day later.</summary>
    internal static DateTime First { get; } = new(2024, 2, 27, 23, 30, 15, 250, DateTimeKind.Unspecified);

    /// <summary>Gets the rows without their times.</summary>
    private static IReadOnlyList<(string? Name, decimal? Amount, bool? Flag)> Rows { get; } =
    [
        ("Ann 100%", Low, true),
        (Second, Shared, false),
        ("O'Brien", null, null),
        (null, Shared, true),
        (@"Back\slash", High, false),
        ("Zoë [x] !y", -Low, true),
    ];

    /// <summary>Defines the table.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The definition.</returns>
    internal static TableModel Create(DialectSource source) => new(
        source.Table(source.Has(DialectFeatures.QuotedNames) ? "select items" : "items"),
        [
            new(Id, source.Integer, true),
            new(Name, source.TextOf(Length)),
            new(Amount, source.Price),
            new(Created, source.Timestamp),
            new(Flag, source.Boolean),
        ],
        [new("pk_items", true, [Id])],
        [],
        [],
        [new("ix_items_name", false, [Name]), new("ix_items_amount", false, [Amount])]);

    /// <summary>Creates and fills the table.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The definition.</returns>
    internal static async Task<TableModel> OpenAsync(DialectSource source)
    {
        var table = Create(source);
        await source.RunAsync(source.Dialect.Create(table));
        for (var index = 0; index < Rows.Count; index++)
        {
            var (name, amount, flag) = Rows[index];
            object?[] values = [index + 1, name, amount, First.AddDays(index), flag];
            var literals = new string[values.Length];
            for (var column = 0; column < values.Length; column++)
            {
                literals[column] = source.Dialect.Literal(values[column], table.Columns[column].Type);
            }

            var names = SqlList.Join(table.Columns, column => source.Dialect.Declared(column.Name));
            await source.Run($"INSERT INTO {source.Dialect.Relation(table.Item)} ({names}) VALUES ({string.Join(SqlList.Comma, literals)})");
        }

        return table;
    }

    /// <summary>Reads the keys that a query returns.</summary>
    /// <param name="source">Source.</param>
    /// <param name="query">Query.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return, or zero for all.</param>
    /// <returns>The keys in the order of the rows.</returns>
    internal static async Task<string> ReadAsync(DialectSource source, TableQuery query, long offset = 0, int count = 0)
    {
        var rows = await source.Query(source.Dialect.Select(query, offset, count));
        return string.Join(',', rows.ConvertAll(static row => Convert.ToString(row[0], CultureInfo.InvariantCulture)));
    }
}
