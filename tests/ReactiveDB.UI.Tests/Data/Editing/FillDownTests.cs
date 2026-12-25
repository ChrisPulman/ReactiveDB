// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Checks copying a row into the rows below it.</summary>
public sealed class FillDownTests
{
    /// <summary>Position of the name.</summary>
    private const int Name = 1;

    /// <summary>Position of the computed column.</summary>
    private const int Double = 2;

    /// <summary>Stored rows.</summary>
    private static readonly object?[][] Rows = [[1, "a", 2], [2, "b", 4], [3, "c", 6], [4, null, 8]];

    /// <summary>Values of the first row fill the others, except in deleted rows and columns that cannot be changed, and one step takes it back.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ValuesAreCopiedDown()
    {
        var table = TestTable.Create("things", "id INTEGER!;name VARCHAR;double INTEGER", "id");
        table = table with { Columns = [table.Columns[0], table.Columns[Name], table.Columns[Double] with { Computed = "id * 2" }] };
        using var rows = new MemoryRows(RowProjector.Names(table.Columns), Rows);
        using var buffer = new EditBuffer(table, rows, null);
        await Assert.That(buffer.Refusal(Name)).IsNull();
        await Assert.That(buffer.Refusal(Double)).IsEqualTo("The source computes 'double', so it cannot be changed.");
        _ = await buffer.DeleteAsync(Double, 1, CancellationToken.None);
        await Assert.That(await buffer.FillDownAsync(1, rows.Count - 1, [Name, Double], CancellationToken.None)).IsEqualTo(rows.Count - 1);
        await Assert.That(Text(buffer)).IsEqualTo("1|a|2;2|b|4;3|c|6;4|b|8");
        buffer.Undo();
        await Assert.That(Text(buffer)).IsEqualTo("1|a|2;2|b|4;3|c|6;4|NULL|8");
    }

    /// <summary>Formats every row.</summary>
    /// <param name="source">Rows.</param>
    /// <returns>Rows separated by semicolons.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(EditBuffer source) => TestRows.Generate(source.Count, ";", index => TestRows.Text(source.Row(index)));
}
