// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks parsing byte sizes.</summary>
public sealed class ParseFormattedBytesTests
{
    /// <summary>Checks supported units and exact unsigned values.</summary>
    /// <param name="text">Size input.</param>
    /// <param name="expected">Expected bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0 B", 0UL)]
    [Arguments("1 byte", 1UL)]
    [Arguments("2 bytes", 2UL)]
    [Arguments(" 1.5kB  ", 1500UL)]
    [Arguments("1 K", 1000UL)]
    [Arguments("1 kilobyte", 1000UL)]
    [Arguments("1 kilobytes", 1000UL)]
    [Arguments("1 M", 1_000_000UL)]
    [Arguments("1 MB", 1_000_000UL)]
    [Arguments("1 megabyte", 1_000_000UL)]
    [Arguments("1 megabytes", 1_000_000UL)]
    [Arguments("1 G", 1_000_000_000UL)]
    [Arguments("1 gigabyte", 1_000_000_000UL)]
    [Arguments("1 gigabytes", 1_000_000_000UL)]
    [Arguments("1 TB", 1_000_000_000_000UL)]
    [Arguments("1 terabyte", 1_000_000_000_000UL)]
    [Arguments("1 terabytes", 1_000_000_000_000UL)]
    [Arguments("1GB", 1_000_000_000UL)]
    [Arguments("1 T", 1_000_000_000_000UL)]
    [Arguments("1 KiB", 1024UL)]
    [Arguments("1 MiB", 1_048_576UL)]
    [Arguments("1.5 GiB", 1_610_612_736UL)]
    [Arguments("1 TiB", 1_099_511_627_776UL)]
    [Arguments("1e-2 KB", 10UL)]
    [Arguments("1E2 B", 100UL)]
    [Arguments("1.9 B", 1UL)]
    [Arguments("18446744073709551615 B", ulong.MaxValue)]
    [Arguments("9223372036854775808 B", 9_223_372_036_854_775_808UL)]
    public async Task Parse(string text, ulong expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT parse_formatted_bytes('{text}') AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Checks invalid inputs.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("parse_formatted_bytes()")]
    [Arguments("parse_formatted_bytes('1 B', '2 B')")]
    [Arguments("parse_formatted_bytes(1)")]
    [Arguments("parse_formatted_bytes('')")]
    [Arguments("parse_formatted_bytes('B')")]
    [Arguments("parse_formatted_bytes('-1 B')")]
    [Arguments("parse_formatted_bytes('1..2 B')")]
    [Arguments("parse_formatted_bytes('1')")]
    [Arguments("parse_formatted_bytes('1 XB')")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Checks overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Overflow()
    {
        const string sql = "SELECT parse_formatted_bytes('18446744073709551616 B') AS result";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }

    /// <summary>Checks null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Null()
    {
        var row = await new Database().Current.QuerySql("SELECT parse_formatted_bytes(NULL) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
    }
}
