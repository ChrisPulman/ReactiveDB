// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal validation boundaries for application table arguments.</summary>
public sealed class ApplicationTableLiteralTests
{
    /// <summary>Rejects a nonempty argument list shorter than the declared arity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingTrailingArgument() =>
        await Assert.That(static () => SqlApplicationArguments.Parse("1", [typeof(int), typeof(int)])).Throws<FormatException>();

    /// <summary>Rejects boolean spellings that are not SQL boolean literals.</summary>
    /// <param name="literal">Invalid boolean token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("'TRUE'")]
    [Arguments("truth")]
    public async Task InvalidBoolean(string literal) =>
        await Assert.That(() => SqlApplicationArguments.Parse(literal, [typeof(bool)])).Throws<FormatException>();

    /// <summary>Accepts a false literal without changing its CLR type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FalseLiteral()
    {
        var values = SqlApplicationArguments.Parse("fAlSe", [typeof(bool)]);
        await Assert.That(values[0]).IsFalse();
    }

    /// <summary>Rejects unquoted text, trailing syntax, and adjacent string expressions.</summary>
    /// <param name="literal">Malformed string argument.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x")]
    [Arguments("abc")]
    [Arguments("'a'x")]
    [Arguments("'a' 'b'")]
    [Arguments("'a'x'b'")]
    public async Task InvalidString(string literal) =>
        await Assert.That(() => SqlApplicationArguments.Parse(literal, [typeof(string)])).Throws<FormatException>();
}
