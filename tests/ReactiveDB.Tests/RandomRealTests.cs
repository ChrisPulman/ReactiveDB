// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks random real scalar evaluation.</summary>
public sealed class RandomRealTests
{
    /// <summary>Projected output label.</summary>
    private const string Value = "value";

    /// <summary>Samples are doubles in range and are evaluated for each row and execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratesPerRow()
    {
        const int runs = 2;
        const int count = 32;
        var database = new Database();
        var values = new HashSet<double>();
        for (var run = 0; run < runs; run++)
        {
            var rows = await database.Current.QuerySql("SELECT random() AS value FROM range(32) r(i)", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(count);
            foreach (var row in rows)
            {
                await Assert.That(row[Value] is double).IsTrue();
                var value = (double)row[Value]!;
                await Assert.That(value >= 0 && value < 1).IsTrue();
                _ = values.Add(value);
            }
        }

        await Assert.That(values.Count > 1).IsTrue();
    }

    /// <summary>Retains the generated value when sorting or deduplicating projected rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdersProjectedValues()
    {
        const int count = 32;
        foreach (var distinct in new[] { string.Empty, "DISTINCT " })
        {
            var sql = $"SELECT {distinct}random() AS value FROM range(32) r(i) ORDER BY value";
            var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(count);
            var previous = 0D;
            foreach (var row in rows)
            {
                var value = (double)row[Value]!;
                await Assert.That(value >= previous).IsTrue();
                previous = value;
            }
        }
    }

    /// <summary>Recognizes actual calls without mistaking quoted values for calls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DetectsCalls()
    {
        await Assert.That(SqlRandom.ContainsCall("'random()' AS value")).IsFalse();
        await Assert.That(SqlRandom.ContainsCall("\"random()\"")).IsFalse();
        await Assert.That(SqlRandom.ContainsCall("'random()' || random ()")).IsTrue();
        await Assert.That(SqlRandom.ContainsCall(Value)).IsFalse();
    }

    /// <summary>Rejects arguments including null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsArguments()
    {
        foreach (var argument in new[] { "1", "NULL" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT random({argument})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
