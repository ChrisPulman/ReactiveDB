// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests Unicode code points and graphemes.</summary>
public sealed class TextCodeTests
{
    /// <summary>Evaluates code functions.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ascii('Ω')", 937)]
    [Arguments("unicode('😀x')", 128_512)]
    [Arguments("ascii('')", 0)]
    [Arguments("unicode('')", -1)]
    [Arguments("ord('A')", 65)]
    [Arguments("unicode('A')", 65)]
    [Arguments("length_grapheme('é👩‍💻')", 2)]
    [Arguments("length_grapheme('')", 0)]
    [Arguments("ascii(NULL)", null)]
    [Arguments("unicode(NULL)", null)]
    [Arguments("length_grapheme(NULL)", null)]
    public async Task Counts(string expression, int? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Creates Unicode scalars.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("chr(65)", "A")]
    [Arguments("chr(128512)", "😀")]
    [Arguments("chr(0)", "\0")]
    [Arguments("chr(NULL)", null)]
    public async Task Character(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid arities.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ascii()")]
    [Arguments("unicode('a','b')")]
    [Arguments("chr()")]
    [Arguments("length_grapheme('a','b')")]
    public async Task InvalidArity(string expression) =>
        await Assert.That(() => new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None)).Throws<FormatException>();

    /// <summary>Rejects invalid Unicode scalar values.</summary>
    /// <param name="code">Invalid code point.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(55_296)]
    [Arguments(1_114_112)]
    public async Task InvalidScalar(int code) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT chr({code}) AS result", CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
}
