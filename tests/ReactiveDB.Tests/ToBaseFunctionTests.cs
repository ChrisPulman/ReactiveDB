// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks positional integer formatting.</summary>
public sealed class ToBaseFunctionTests
{
    /// <summary>Converts and pads values without losing integer precision.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Formats()
    {
        const int zeros = 63;
        await GroupingAssertions.CheckAsync(
            "SELECT to_base(42, 16, 5), to_base(0, 2), to_base(35, 36), to_base(9223372036854775807, 16), to_base(2, 2, 1), to_base(0, 10, 0)",
            [["0002A", "0", "Z", "7FFFFFFFFFFFFFFF", "10", "0"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT to_base(NULL, 2), to_base(1, NULL), to_base(1, 2, NULL), to_base(1, 2, 64)",
            [[null, null, null, $"{new string('0', zeros)}1"]]);
    }

    /// <summary>Rejects invalid bounds, arity and input kinds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT to_base(1)", "SELECT to_base(1, 2, 3, 4)", "SELECT to_base(-1, 2)", "SELECT to_base(1, 1)", "SELECT to_base(1, 37)",
            "SELECT to_base(1, 2, -1)", "SELECT to_base(1, 2, 65)", "SELECT to_base('x', 2)", "SELECT to_base(1.5, 2)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Accepts integral CLR representations used by row readers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IntegralReaders()
    {
        const long binary = 2;
        object[] values = [(byte)1, (sbyte)1, (short)1, (ushort)1, 1, 1U, 1L];
        var convert = SqlToBase.Bind<object>([static value => value, static _ => binary]);
        foreach (var value in values)
        {
            await Assert.That(convert(value)).IsEqualTo("1");
        }
    }
}
