// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL brace formatting.</summary>
public sealed class StringFormatTests
{
    /// <summary>Checks templates, indices, precision, padding and nulls.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("format('hello')", "hello")]
    [Arguments("format('')", "")]
    [Arguments("format('{} {}', 42, 'hi')", "42 hi")]
    [Arguments("format('{1} {0} {1}', 'right', 'happy')", "happy right happy")]
    [Arguments("format('{{{0}}}', 5)", "{5}")]
    [Arguments("format('{}', true)", "true")]
    [Arguments("format('{}', false)", "false")]
    [Arguments("format('{:04d}', 33)", "0033")]
    [Arguments("format('{:04d}', -33)", "-033")]
    [Arguments("format('{:0}', -33)", "-33")]
    [Arguments("format('{:d}', 33)", "33")]
    [Arguments("format('{:x} {:X}', 255, 255)", "ff FF")]
    [Arguments("format('{:.2f}', 4.567)", "4.57")]
    [Arguments("format('{:f}', 4.5)", "4.500000")]
    [Arguments("format('{:e}', 4.5)", "4.500000e+00")]
    [Arguments("format('{:E}', 4.5)", "4.500000E+00")]
    [Arguments("format('{:.1e} {:.1E}', 4.5, 4.5)", "4.5e+00 4.5E+00")]
    [Arguments("format('{:5}', 'hi')", "hi   ")]
    [Arguments("format('{:>5s}', 'hi')", "   hi")]
    [Arguments("format('{:*^5s}', 'hi')", "*hi**")]
    [Arguments("format('{:<5d}', 3)", "3    ")]
    [Arguments("format('{:.2s}', 'hello')", "he")]
    [Arguments("format('{:.9s}', 'hi')", "hi")]
    [Arguments("format('{:02s}', 'a')", "a ")]
    [Arguments("format('{:2d}', 333)", "333")]
    [Arguments("format(NULL, 1)", null)]
    [Arguments("format('{}', NULL)", null)]
    public async Task Formats(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid templates.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("format()")]
    [Arguments("format('{')")]
    [Arguments("format('}')")]
    [Arguments("format('{0} {}', 1, 2)")]
    [Arguments("format('{} {0}', 1, 2)")]
    [Arguments("format('{2}', 1)")]
    [Arguments("format('{}')")]
    [Arguments("format('{oops}', 1)")]
    [Arguments("format('{:q}', 1)")]
    [Arguments("format('{:A}', 1)")]
    [Arguments("format('{:f}', 'hello')")]
    [Arguments("format('{:f}', true)")]
    [Arguments("format('{:xx}', 1)")]
    [Arguments("format('{:1000001}', 1)")]
    [Arguments("format('{:.100f}', 1)")]
    [Arguments("format('{:.f}', 1)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
