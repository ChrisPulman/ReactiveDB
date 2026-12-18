// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks month lengths and case conversion aliases.</summary>
public sealed class DaysInMonthTests
{
    /// <summary>Days in common February.</summary>
    private const int CommonFebruary = 28;

    /// <summary>Days in leap February.</summary>
    private const int LeapFebruary = 29;

    /// <summary>Days in a short month.</summary>
    private const int ShortMonth = 30;

    /// <summary>Days in a long month.</summary>
    private const int LongMonth = 31;

    /// <summary>Single input row.</summary>
    private static readonly int[] Input = [1];

    /// <summary>Checks leap centuries, common years, and month boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Calendar()
    {
        const string sql = "SELECT days_in_month(DATE '1900-02-01'), days_in_month(DATE '2000-02-29'), "
            + "days_in_month(DATE '2023-02-01'), days_in_month(TIMESTAMP '2024-02-29 23:59:59'), "
            + "days_in_month(DATE '2024-04-01'), days_in_month(DATE '9999-12-31'), "
            + "days_in_month(make_timestamptz(2024,2,1,0,0,0)), days_in_month(NULL)";
        await GroupingAssertions.CheckAsync(sql, [[CommonFebruary, LeapFebruary, CommonFebruary, LeapFebruary, ShortMonth, LongMonth, LeapFebruary, null]]);
    }

    /// <summary>Uses UTC calendar fields for offset timestamps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Offset()
    {
        var value = new DateTimeOffset(2024, 3, 1, 0, 30, 0, TimeSpan.FromHours(1));
        var columns = new Dictionary<string, Func<int, object?>> { ["v"] = _ => value };
        var row = await Input.ToAsyncEnumerable().QuerySql("SELECT days_in_month(v) AS result FROM inputs", columns).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(LeapFebruary);
    }

    /// <summary>Checks case conversion aliases and null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CaseAliases() =>
        GroupingAssertions.CheckAsync("SELECT lcase('HeLLo'), ucase('HeLLo'), lcase(NULL), ucase(NULL)", [["hello", "HELLO", null, null]]);

    /// <summary>Rejects unsupported inputs and argument counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT days_in_month(1)", "SELECT days_in_month(TIME '12:00:00')", "SELECT days_in_month('2024-02-01')",
            "SELECT days_in_month()", "SELECT days_in_month(1,2)", "SELECT lcase()", "SELECT ucase(1,2)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
