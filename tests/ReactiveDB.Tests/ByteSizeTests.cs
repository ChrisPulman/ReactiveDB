// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests formatting byte counts.</summary>
public sealed class ByteSizeTests
{
    /// <summary>Checks units, signs, truncation, and nulls.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("format_bytes(0)", "0 bytes")]
    [Arguments("format_bytes(1)", "1 byte")]
    [Arguments("format_bytes(-1)", "-1 byte")]
    [Arguments("format_bytes(-1023)", "-1023 bytes")]
    [Arguments("format_bytes(1023)", "1023 bytes")]
    [Arguments("format_bytes(1024)", "1.0 KiB")]
    [Arguments("formatReadableSize(2007)", "1.9 KiB")]
    [Arguments("format_bytes(-16000)", "-15.6 KiB")]
    [Arguments("format_bytes(1048576)", "1.0 MiB")]
    [Arguments("format_bytes(1073741824)", "1.0 GiB")]
    [Arguments("format_bytes(1099511627776)", "1.0 TiB")]
    [Arguments("format_bytes(1125899906842624)", "1.0 PiB")]
    [Arguments("format_bytes(1152921504606846976)", "1024.0 PiB")]
    [Arguments("format_bytes(-9223372036854775807 - 1)", "-8192.0 PiB")]
    [Arguments("format_bytes(NULL)", null)]
    public async Task Format(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Checks invalid arity.</summary>
    /// <param name="expression">Invalid call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("format_bytes()")]
    [Arguments("formatReadableSize(1, 2)")]
    public async Task Invalid(string expression) =>
        await Assert.That(() => new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None)).Throws<FormatException>();
}
