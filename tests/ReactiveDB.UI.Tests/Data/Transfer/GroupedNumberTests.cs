// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks that numbers with separated thousands keep their size in every way of writing them.</summary>
public sealed class GroupedNumberTests
{
    /// <summary>Name of the destination.</summary>
    private const string Items = "items";

    /// <summary>Type of whole numbers.</summary>
    private const string Whole = "INTEGER";

    /// <summary>Type of numbers with decimals.</summary>
    private const string Real = "DOUBLE";

    /// <summary>Type of everything else.</summary>
    private const string Text = "VARCHAR";

    /// <summary>The separators of the file decide what a comma and a point mean, and values that are no numbers stay text.</summary>
    /// <param name="values">Rows of the file.</param>
    /// <param name="type">Expected type.</param>
    /// <param name="stored">Expected values.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("1,\"1,234\"\n2,\"12,500\"\n3,999", Whole, "1234, 12500, 999")]
    [Arguments("1,\"1,234.50\"\n2,\"1,000,000.25\"\n3,-7", Real, "1234.5, 1000000.25, -7")]
    [Arguments("1;1.234,50\n2;99,95\n3;1.234", Real, "1234.5, 99.95, 1234")]
    [Arguments("1;1,250\n2;12,375", Real, "1.25, 12.375")]
    [Arguments("1;1.234\n2;12.500", Real, "1.234, 12.5")]
    [Arguments("1;1\u00a0234,50\n2;-12 500,00", Real, "1234.5, -12500")]
    [Arguments("1;1'234.50\n2;12.00", Real, "1234.5, 12")]
    [Arguments("1,\"0,123\"\n2,\"0,5\"", Real, "0.123, 0.5")]
    [Arguments("1;1.23.456\n2;1", Text, "1.23.456, 1")]
    [Arguments("1;192.168.100.200\n2;192.168.100.201", Text, "192.168.100.200, 192.168.100.201")]
    [Arguments("1;555 123 456\n2;555 123 457", Text, "555 123 456, 555 123 457")]
    public async Task ThousandsAreKept(string values, string type, string stored)
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var rows = await ImportFiles.ReadAsync(directory, "grouped.csv", $"id{values[1]}value\n{values}\n");
        var culture = ImportCulture.Detect(rows).Culture;
        var columns = ImportMapping.ForNew(rows, culture, null);
        await Assert.That(columns[1].Type).IsEqualTo(type);
        _ = await ImportFiles.RunAsync(new(rows, columns, session, new(CatalogKind.Table, Items), ImportMode.Create, culture));
        await Assert.That(await StoredAsync(session)).IsEqualTo(stored);
    }

    /// <summary>A person who chooses a number for digits between spaces gets the number.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ChosenTypeWins()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var rows = await ImportFiles.ReadAsync(directory, "spaces.csv", "id;value\n1;555 123 456\n2; 12 \n");
        var culture = ImportCulture.Detect(rows).Culture;
        var columns = Array.ConvertAll([.. ImportMapping.ForNew(rows, culture, null)], static column => column.Name == "value" ? column with { Type = "BIGINT" } : column);
        _ = await ImportFiles.RunAsync(new(rows, columns, session, new(CatalogKind.Table, Items), ImportMode.Create, culture));
        await Assert.That(await StoredAsync(session)).IsEqualTo("555123456, 12");
    }

    /// <summary>Reads the stored values.</summary>
    /// <param name="session">Destination.</param>
    /// <returns>Values with commas between them.</returns>
    private static async Task<string> StoredAsync(IDataSession session) =>
        (await SessionReader.TextAsync(session, "SELECT value FROM items ORDER BY id")).Replace(";", ", ", StringComparison.Ordinal);
}
