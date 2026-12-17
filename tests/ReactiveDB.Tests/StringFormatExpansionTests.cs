// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises grouping and dynamic specifications.</summary>
public sealed class StringFormatExpansionTests
{
    /// <summary>Checks formatted results.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("format('{:t,}', -1234567)", "-1,234,567")]
    [Arguments("format('{:t_}', 1234567)", "1_234_567")]
    [Arguments("format('{:{}}', 12, 5)", "   12")]
    [Arguments("format('{0:.{1}f}', 1.234, 2)", "1.23")]
    [Arguments("format('{0:{1}.{2}f}', 1.234, 6, 2)", "  1.23")]
    public async Task Formats(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid dynamic and grouping fields.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("format('{:t}', 1)")]
    [Arguments("format('{:t,}', 'text')")]
    [Arguments("format('{:{}}', 1, -1)")]
    [Arguments("format('{:{}}', 1, '5')")]
    [Arguments("format('{:{}}', 1, 5.0)")]
    [Arguments("format('{:{}}', 1, true)")]
    [Arguments("format('{:{:d}}', 1, 5)")]
    [Arguments("format('{:{:{}}}', 1, 5, 6)")]
    [Arguments("format('{0:{999999999999999999}}', 1, 5)")]
    [Arguments("format('{:{}}', 1, 1.5)")]
    [Arguments("format('{:{0}}', 1)")]
    [Arguments("format('{0:{}}', 1)")]
    [Arguments("format('{:{}}', 1)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
