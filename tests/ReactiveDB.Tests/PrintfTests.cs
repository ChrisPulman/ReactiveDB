// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests percent-based SQL formatting.</summary>
public sealed class PrintfTests
{
    /// <summary>Checks conversions, padding, positions and nulls.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("printf('hello {}')", "hello {}")]
    [Arguments("printf('')", "")]
    [Arguments("printf('%%')", "%")]
    [Arguments("printf('%s %d', 'hi', 42)", "hi 42")]
    [Arguments("printf('%2$s %1$s', 'right', 'happy')", "happy right")]
    [Arguments("printf('%5s|%-5s', 'hi', 'a')", "   hi|a    ")]
    [Arguments("printf('%.2s|%.9s','hello','hi')", "he|hi")]
    [Arguments("printf('%04d|%04d',33,-33)", "0033|-033")]
    [Arguments("printf('%0d',-3)", "-3")]
    [Arguments("printf('%.4d',33)", "0033")]
    [Arguments("printf('%x %X',255,255)", "ff FF")]
    [Arguments("printf('%.2f|%f',4.567,4.5)", "4.57|4.500000")]
    [Arguments("printf('%e %E',4.5,4.5)", "4.500000e+00 4.500000E+00")]
    [Arguments("printf('%02s','a')", " a")]
    [Arguments("printf('%07.2f',4.5)", "0004.50")]
    [Arguments("printf('%07.3d',4)", "    004")]
    [Arguments("printf('%0.2e',4.5)", "4.50e+00")]
    [Arguments("printf('%0.2E',4.5)", "4.50E+00")]
    [Arguments("printf(NULL,1)", null)]
    [Arguments("printf('%s',NULL)", null)]
    public async Task Formats(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid conversions.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("printf()")]
    [Arguments("printf('%')")]
    [Arguments("printf('%q',1)")]
    [Arguments("printf('%0$s','x')")]
    [Arguments("printf('%s')")]
    [Arguments("printf('%2$s','a')")]
    [Arguments("printf('%1000001s','a')")]
    [Arguments("printf('%.100s','a')")]
    [Arguments("printf('%s',1)")]
    [Arguments("printf('%f','x')")]
    [Arguments("printf('%d',true)")]
    [Arguments("printf('%.f',1)")]
    [Arguments("printf('%999999999999999999999s','x')")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
