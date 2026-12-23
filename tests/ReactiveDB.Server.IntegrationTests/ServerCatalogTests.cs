// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks live server table and column catalog metadata.</summary>
public sealed class ServerCatalogTests
{
    /// <summary>Shared read-only fixture table.</summary>
    private const string Events = "rx_events";

    /// <summary>Shared write fixture table.</summary>
    private const string Writes = "rx_writes";

    /// <summary>Catalog table name field.</summary>
    private const string TableName = "table_name";

    /// <summary>Catalog schema name field.</summary>
    private const string TableSchema = "table_schema";

    /// <summary>Expected number of fixture columns.</summary>
    private const int ColumnCount = 3;

    /// <summary>Lists both fixture tables with the selected schema and base-table type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TablesIncludeFixtureSchema()
    {
        var fixture = await ServerFixture.OpenAsync();
        var rows = await fixture.TablesAsync(CancellationToken.None).ToArrayAsync();
        foreach (var name in new[] { Events, Writes })
        {
            var matching = new List<IReadOnlyDictionary<string, object?>>();
            foreach (var row in rows)
            {
                if (string.Equals(Value(row, TableName) as string, name, StringComparison.OrdinalIgnoreCase))
                {
                    matching.Add(row);
                }
            }

            await Assert.That(matching.Count).IsEqualTo(1);
            await Assert.That(Value(matching[0], TableSchema)).IsEqualTo(fixture.Schema);
            await Assert.That(Value(matching[0], "table_type")).IsEqualTo("BASE TABLE");
        }
    }

    /// <summary>Lists fixture columns in declared ordinal order with correct nullability.</summary>
    /// <param name="table">Fixture table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Events)]
    [Arguments(Writes)]
    public async Task ColumnsHaveDeclaredOrderAndNullability(string table)
    {
        var fixture = await ServerFixture.OpenAsync();
        var rows = await fixture.ColumnsAsync(table, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ColumnCount);
        string[] names = ["id", "device", "reading"];
        string[] nullable = ["NO", "NO", "YES"];
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(Value(rows[index], "column_name")).IsEqualTo(names[index]);
            await Assert.That(Convert.ToInt32(Value(rows[index], "ordinal_position"), CultureInfo.InvariantCulture)).IsEqualTo(index + 1);
            await Assert.That(Value(rows[index], "is_nullable")).IsEqualTo(nullable[index]);
            await Assert.That(string.IsNullOrWhiteSpace(Value(rows[index], "data_type") as string)).IsFalse();
        }
    }

    /// <summary>Finds a catalog field regardless of provider-specific column-name casing.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="name">Expected field name.</param>
    /// <returns>The corresponding value.</returns>
    /// <exception cref="KeyNotFoundException">The field is absent.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Value(IReadOnlyDictionary<string, object?> row, string name)
    {
        foreach (var pair in row)
        {
            if (pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        throw new KeyNotFoundException($"Missing catalog field '{name}'.");
    }
}
