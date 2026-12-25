// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Tests for the text about finished maintenance.</summary>
public sealed class MaintenanceAnswerTests
{
    /// <summary>More rows than a message shows.</summary>
    private const int Many = 300;

    /// <summary>Columns of an answer of MySQL.</summary>
    private static readonly string[] Tables = ["Table", "Op", "Msg_type", "Msg_text"];

    /// <summary>Columns of an answer of SQLite.</summary>
    private static readonly string[] Log = ["busy", "log", "checkpointed"];

    /// <summary>Good news is one line for each table, and problems name their kind.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TablesAreDescribed()
    {
        var text = await ReadAsync(Tables, ["shop.a", "check", "status", "OK"], ["shop.b", "check", "error", "Corrupt"]);
        await Assert.That(text).IsEqualTo($"shop.a: OK{Environment.NewLine}shop.b: error: Corrupt");
    }

    /// <summary>A merged log needs no message, and one that is in use tells what to do.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BusyLogIsExplained()
    {
        await Assert.That(await ReadAsync(Log, [0L, 0L, 0L])).IsEmpty();
        await Assert.That(await ReadAsync(Log, [1L, 1L, 0L])).Contains("could not be merged completely");
    }

    /// <summary>Other answers keep their titles and end after many rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherAnswersAreShortened()
    {
        await Assert.That(await ReadAsync(["Info"])).IsEmpty();
        await Assert.That(await ReadAsync(["a", "b"], [1L, null])).StartsWith($"a  b{Environment.NewLine}1");
        var lines = (await ReadAsync(["Info"], [.. Enumerable.Repeat<object?[]>(["x"], Many)])).Split(Environment.NewLine);
        await Assert.That(lines.Length).IsLessThan(Many);
        await Assert.That(lines[^1]).IsEqualTo("…");
    }

    /// <summary>Reads an answer.</summary>
    /// <param name="columns">Column names.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>The text.</returns>
    private static Task<string> ReadAsync(string[] columns, params object?[][] rows)
    {
        var names = new ColumnNames();
        names.Set(columns);
        return MaintenanceAnswer.ReadAsync(new(names, rows.ToAsyncEnumerable()), CancellationToken.None);
    }
}
