// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks nested list and fixed array COPY through JSON.</summary>
public sealed class CopyNestedListTests
{
    /// <summary>Expected number of exported rows.</summary>
    private const long RowCount = 3;

    /// <summary>Shared source and destination declarations.</summary>
    private const string Columns = "id INTEGER, vals INTEGER[], pair INTEGER[2], grid INTEGER[][]";

    /// <summary>Nested values remain JSON arrays and round-trip into declared SQL types.</summary>
    /// <param name="arrayMode">Whether to export a single outer JSON array.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTrip(bool arrayMode)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Columns})");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, [1,NULL,3], [4,NULL], [[1,2],[],NULL,[3,NULL]]), (2, [], [8,9], []), (3, NULL, NULL, NULL)");
        var options = arrayMode ? "(FORMAT json, ARRAY true)" : "(FORMAT json)";
        await Assert.That(await root.ExecuteAsync($"COPY src TO 'values.json' {options}")).IsEqualTo(RowCount);
        var text = await File.ReadAllTextAsync(root.Combine("values.json"));
        if (!arrayMode)
        {
            await Assert.That(text.EndsWith('\n')).IsTrue();
            text = $"[{string.Join(',', text.Split('\n', StringSplitOptions.RemoveEmptyEntries))}]";
        }

        using var document = JsonDocument.Parse(text);
        var rows = document.RootElement;
        await Assert.That(rows.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(rows.GetArrayLength()).IsEqualTo((int)RowCount);
        await Assert.That(rows[0].GetProperty("vals").GetRawText()).IsEqualTo("[1,null,3]");
        await Assert.That(rows[0].GetProperty("pair").GetRawText()).IsEqualTo("[4,null]");
        await Assert.That(rows[0].GetProperty("grid").GetRawText()).IsEqualTo("[[1,2],[],null,[3,null]]");
        await Assert.That(rows[1].GetProperty("vals").GetArrayLength()).IsEqualTo(0);
        await Assert.That(rows[1].GetProperty("grid").GetArrayLength()).IsEqualTo(0);
        await Assert.That(rows[2].GetProperty("vals").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(rows[2].GetProperty("pair").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(rows[2].GetProperty("grid").ValueKind).IsEqualTo(JsonValueKind.Null);

        _ = await root.ExecuteAsync($"CREATE TABLE dst ({Columns})");
        await Assert.That(await root.ExecuteAsync("COPY dst FROM 'values.json' (FORMAT json)")).IsEqualTo(RowCount);
        const string projection = "SELECT id, array_length(vals) AS n, vals[1] AS a, vals[2] AS b, vals[3] AS c, "
            + "pair[1] AS p, pair[2] AS q, array_length(grid) AS g, array_length(grid[2]) AS h, grid[1][2] AS x, grid[4][2] AS y";
        var actual = await TransferRoot.RowsAsync(root.Database.Current, $"{projection} FROM dst ORDER BY id");
        var expected = await TransferRoot.RowsAsync(root.Database.Current, $"{projection} FROM src ORDER BY id");
        await Assert.That(actual).IsEquivalentTo(expected);
    }

    /// <summary>Invalid fixed array lengths reject the entire import in either JSON framing mode.</summary>
    /// <param name="arrayMode">Whether input records use an outer JSON array.</param>
    /// <param name="bad">Record with an invalid fixed array length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "{\"id\":2,\"p\":[1],\"q\":[[1,2]]}")]
    [Arguments(true, "{\"id\":2,\"p\":[1],\"q\":[[1,2]]}")]
    [Arguments(false, "{\"id\":2,\"p\":[1,2,3],\"q\":[[1,2]]}")]
    [Arguments(true, "{\"id\":2,\"p\":[1,2,3],\"q\":[[1,2]]}")]
    [Arguments(false, "{\"id\":2,\"p\":[1,2],\"q\":[[1]]}")]
    [Arguments(true, "{\"id\":2,\"p\":[1,2],\"q\":[[1]]}")]
    public async Task RejectsWrongShape(bool arrayMode, string bad)
    {
        const string valid = "{\"id\":1,\"p\":[1,2],\"q\":[[1,2]]}";
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, p INTEGER[2], q INTEGER[2][])");
        var text = arrayMode ? $"[{valid},{bad}]" : $"{valid}\n{bad}\n";
        await File.WriteAllTextAsync(root.Combine("invalid.json"), text);
        var snapshot = root.Database.Current;
        await Assert.That(async () => await root.ExecuteAsync("COPY dst FROM 'invalid.json' (FORMAT json)")).Throws<FormatException>();
        await Assert.That(root.Database.Current).IsSameReferenceAs(snapshot);
        await Assert.That(await root.Database.Current.QuerySql("SELECT * FROM dst", CancellationToken.None).AnyAsync()).IsFalse();
    }
}
