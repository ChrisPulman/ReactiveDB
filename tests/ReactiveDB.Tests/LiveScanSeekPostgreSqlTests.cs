// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks PostgreSQL keyset bounds through the public dictionary scan.</summary>
public sealed class LiveScanSeekPostgreSqlTests
{
    /// <summary>Escaped schema and table in generated SQL.</summary>
    private const string Relation = "\"sch\"\"ema\".\"ta\"\"ble\"";

    /// <summary>Qualified first sort key.</summary>
    private const string First = $"{Relation}.\"i\"\"d\"";

    /// <summary>Qualified second sort key.</summary>
    private const string Second = $"{Relation}.\"name\"";

    /// <summary>First non-null bound value.</summary>
    private const int LowerBound = 10;

    /// <summary>Fixture value within the cursor range.</summary>
    private const int Inside = 20;

    /// <summary>Upper bound value.</summary>
    private const int UpperBound = 100;

    /// <summary>Expected fixture row and null-cursor parameter count.</summary>
    private const int PairCount = 2;

    /// <summary>Preserves result order and binds mixed-direction bounds after existing filters.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task MixedAfterAndBefore()
    {
        const int expectedParameters = 6;
        const long pageSize = 2;
        var table = new DataTable();
        _ = table.Columns.Add("id", typeof(int));
        _ = table.Columns.Add("name", typeof(string));
        _ = table.Rows.Add(Inside, "z");
        _ = table.Rows.Add(Inside, "a");
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan
        {
            Columns = ["i\"d", "name"],
            Filters = [new("state", RelationalComparison.Equal, "active")],
            OrderBy = [new("i\"d", false), new("name", true)],
            After = [LowerBound, "a"],
            Before = [UpperBound, "z"],
            Limit = pageSize,
        };

        var stream = PostgreSqlLive.ScanAsync(database, "ta\"ble", "sch\"ema", options, CancellationToken.None);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        var rows = await stream.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        await Assert.That(rows[0]["name"]).IsEqualTo("z");
        await Assert.That(rows[1]["name"]).IsEqualTo("a");

        var command = connection.Commands[0];
        var sql = command.CommandText;
        await Assert.That(sql.StartsWith($"SELECT {First}, {Second} FROM {Relation} WHERE {Relation}.\"state\" = @p0 AND ", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.Contains($"{First} > @after0 OR {First} IS NULL", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.Contains($"{First} = @after0 AND", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.Contains($"{Second} < @after1", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.Contains($"{First} < @before0", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.Contains($"{First} = @before0 AND", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.Contains($"{Second} > @before1 OR {Second} IS NULL", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sql.EndsWith($" ORDER BY {First} ASC, {Second} DESC LIMIT @limit", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.Parameters.Count).IsEqualTo(expectedParameters);
        string[] names = ["@p0", "@after0", "@after1", "@before0", "@before1", "@limit"];
        object[] values = ["active", LowerBound, "a", UpperBound, "z", pageSize];
        for (var index = 0; index < names.Length; index++)
        {
            await Assert.That(command.Parameters[index].ParameterName).IsEqualTo(names[index]);
            await Assert.That(command.Parameters[index].Value).IsEqualTo(values[index]);
        }

        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Uses null predicates and omits null-valued cursor parameters.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task NullCursorComponents()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan { OrderBy = [new("i\"d", false), new("name", true)], After = [null, Inside], Before = [UpperBound, DBNull.Value] };

        _ = await PostgreSqlLive.ScanAsync(database, "ta\"ble", "sch\"ema", options, CancellationToken.None).ToArrayAsync();
        var command = connection.Commands[0];
        await Assert.That(command.CommandText.Contains("1 = 0", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.CommandText.Contains($"{First} IS NULL", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.CommandText.Contains($"{Second} < @after1", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.CommandText.Contains($"{First} < @before0", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.Parameters.Count).IsEqualTo(PairCount);
        await Assert.That(command.Parameters[0].ParameterName).IsEqualTo("@after1");
        await Assert.That(command.Parameters[0].Value).IsEqualTo(Inside);
        await Assert.That(command.Parameters[1].ParameterName).IsEqualTo("@before0");
        await Assert.That(command.Parameters[1].Value).IsEqualTo(UpperBound);
    }
}
