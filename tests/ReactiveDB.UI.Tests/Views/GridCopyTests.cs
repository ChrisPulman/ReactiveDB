// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks copied text and statistics of selected cells.</summary>
public sealed class GridCopyTests
{
    /// <summary>Rows with numbers, text that needs escapes, a flag and a missing value.</summary>
    private static readonly object?[][] Rows =
    [
        [1, "Tea", true, 1.5M],
        [2, "a|b\t\"c\"", null, 2.5M],
        [3, "O'Neil", false, null],
    ];

    /// <summary>Selected columns, without the hidden third one.</summary>
    private static readonly int[] Visible = [0, 1, 3];

    /// <summary>Styles with their text for the first two rows.</summary>
    private static readonly (CopyStyle Style, string Text)[] Styles =
    [
        (CopyStyle.Plain, "1\tTea\t1.5\n2\t\"a|b\t\"\"c\"\"\"\t2.5"),
        (CopyStyle.Headers, "id\tname\tunit price\n1\tTea\t1.5\n2\t\"a|b\t\"\"c\"\"\"\t2.5"),
        (CopyStyle.Insert, "INSERT INTO goods (id, name, \"unit price\") VALUES\n  (1, 'Tea', 1.5),\n  (2, 'a|b\t\"c\"', 2.5);"),
        (CopyStyle.Json, "[\n  {\"id\":1,\"name\":\"Tea\",\"unit price\":1.5},\n  {\"id\":2,\"name\":\"a|b\\t\\\"c\\\"\",\"unit price\":2.5}\n]"),
        (CopyStyle.Markdown, "| id | name | unit price |\n| --- | --- | --- |\n| 1 | Tea | 1.5 |\n| 2 | a\\|b\t\"c\" | 2.5 |\n"),
    ];

    /// <summary>Every style honors hidden columns and escapes its separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsEveryStyle()
    {
        using var rows = Create();
        foreach (var (style, text) in Styles)
        {
            var copied = await GridCopy.FormatAsync(new(rows, 0, 1, Visible, style) { Table = "goods" }, CancellationToken.None);
            await Assert.That(copied.ReplaceLineEndings("\n")).IsEqualTo(text);
        }

        var single = await GridCopy.FormatAsync(new(rows, 1, 1, [1], CopyStyle.Plain), CancellationToken.None);
        await Assert.That(single).IsEqualTo((string)Rows[1][1]!);
        var quoted = await GridCopy.FormatAsync(new(rows, Rows.Length - 1, Rows.Length - 1, Visible, CopyStyle.Insert), CancellationToken.None);
        await Assert.That(quoted).EndsWith("(3, 'O''Neil', NULL);");
    }

    /// <summary>Lists and maps stay structured in JSON.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsStructureInJson()
    {
        using var rows = new RowList("tags", "facts");
        rows.Replace([[Visible, new Dictionary<object, object?> { ["size"] = 1, [1] = null }]]);
        var copied = await GridCopy.FormatAsync(new(rows, 0, 0, [0, 1], CopyStyle.Json), CancellationToken.None);
        await Assert.That(copied).Contains("{\"tags\":[0,1,3],\"facts\":{\"size\":1,\"1\":null}}");
    }

    /// <summary>Statistics ignore missing values and text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SummarizesNumbers()
    {
        using var rows = Create();
        var range = new GridRange(0, 0, Rows.Length - 1, Rows[0].Length - 1);
        var all = await GridSummary.ReadAsync(rows, range, Visible, CancellationToken.None);
        await Assert.That(all.Text).IsEqualTo("9 cells, 8 not null, sum 10, average 2, minimum 1, maximum 3");
        var text = await GridSummary.ReadAsync(rows, range, [1], CancellationToken.None);
        await Assert.That(text.Text).IsEqualTo("3 cells");
    }

    /// <summary>Creates the rows.</summary>
    /// <returns>A list.</returns>
    private static RowList Create()
    {
        var rows = new RowList("id", "name", "flag", "unit price");
        rows.Replace(Rows);
        return rows;
    }
}
