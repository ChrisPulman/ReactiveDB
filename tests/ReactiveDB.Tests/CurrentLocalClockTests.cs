// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit local clock functions against their UTC aliases.</summary>
public sealed class CurrentLocalClockTests
{
    /// <summary>Shares the statement clock across rows, aliases and enumeration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Statement()
    {
        const int count = 3;
        var query = new Database().Current.QuerySql(
            "SELECT current_localtime() AS t, current_localtimestamp() AS ts, localtime AS lt, localtimestamp AS lts, now() AS n FROM range(3)",
            CancellationToken.None);
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        var timestamp = (DateTime)rows[0]["ts"]!;
        await Assert.That(timestamp.Kind).IsEqualTo(DateTimeKind.Unspecified);
        foreach (var row in rows)
        {
            await Assert.That(row["ts"]).IsEqualTo(timestamp);
            await Assert.That(row["lts"]).IsEqualTo(timestamp);
            await Assert.That(((DateTime)row["lts"]!).Kind).IsEqualTo(DateTimeKind.Unspecified);
            await Assert.That(((DateTime)row["n"]!).Kind).IsEqualTo(DateTimeKind.Utc);
            await Assert.That(row["n"]).IsEqualTo(timestamp);
            await Assert.That(row["t"]).IsEqualTo(TimeOnly.FromDateTime(timestamp));
            await Assert.That(row["lt"]).IsEqualTo(row["t"]);
        }

        await Assert.That((await query.FirstAsync())["ts"]).IsEqualTo(timestamp);
    }

    /// <summary>Shares the transaction start between separately bound statements.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Transaction() => _ = await new Database().WriteAsync(
            static async (tx, token) =>
            {
                var first = await tx.QuerySql("SELECT current_localtimestamp() AS ts", token).SingleAsync(token);
                var second = await tx.QuerySql("SELECT current_localtimestamp() AS ts, current_localtime() AS t", token).SingleAsync(token);
                await Assert.That(second["ts"]).IsEqualTo(first["ts"]);
                await Assert.That(second["t"]).IsEqualTo(TimeOnly.FromDateTime((DateTime)first["ts"]!));
            },
            CancellationToken.None);

    /// <summary>Rejects operands, including null, and preserves literal text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArguments()
    {
        foreach (var sql in new[]
        {
            "SELECT current_localtime(1)", "SELECT current_localtimestamp(NULL)", "SELECT current_localtime(NULL)",
            "SELECT current_localtimestamp(1)", "SELECT current_localtimx()", "SELECT current_localtimestamx()",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        await GroupingAssertions.CheckAsync("SELECT 'current_localtime()', 'current_localtimestamp()'", [["current_localtime()", "current_localtimestamp()"]]);
    }

    /// <summary>Rejects near matches instead of binding them as clock functions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnknownClockNames()
    {
        foreach (var function in new[]
        {
            "CURRENT_QUERY", "TODAY", "GET_CURRENT_TIME", "CURRENT_LOCALTIME", "NOW",
            "TRANSACTION_TIMESTAMP", "GET_CURRENT_TIMESTAMP", "CURRENT_LOCALTIMESTAMP",
        })
        {
            for (var index = 0; index < function.Length; index++)
            {
                var unknown = string.Create(function.Length, (function, index), static (span, state) =>
                {
                    state.function.AsSpan().CopyTo(span);
                    span[state.index] = 'x';
                });
                await Assert.That(SqlClock.Function(unknown)).IsNull();
                var sql = $"SELECT {unknown}()";
                await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            }
        }
    }
}
