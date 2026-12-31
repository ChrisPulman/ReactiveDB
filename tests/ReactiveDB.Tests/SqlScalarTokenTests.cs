// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares token boundaries with the complete scalar grammar.</summary>
public sealed class SqlScalarTokenTests
{
    /// <summary>Checks all printable ASCII pairs, including operator prefixes and numeric transitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PrintablePairs()
    {
        for (var first = '!'; first <= '~'; first++)
        {
            for (var second = ' '; second <= '~'; second++)
            {
                var text = $"{first}{second}";
                var actual = SqlScalarToken.Read(text);

                // The grammar cannot look ahead for an element slot, so the reader alone recognizes the prefix operator.
                var expected = text == "^@" ? text : SqlGrammar.ScalarToken.Match(text).Value;
                if (!string.Equals(actual, expected, StringComparison.Ordinal))
                {
                    await Assert.That(actual).IsEqualTo(expected);
                }
            }
        }

        await Assert.That(SqlScalarToken.Read(string.Empty)).IsEmpty();
    }

    /// <summary>Checks complex tokens, non-ASCII continuations and complete expressions.</summary>
    /// <param name="input">Expression suffix.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("xλ.µ rest")]
    [Arguments("1٢3.45E-6 + x")]
    [Arguments("2.5e-3,4")]
    [Arguments("7E+3")]
    [Arguments("1e2")]
    [Arguments("a.b.c")]
    [Arguments("αβ.γ")]
    [Arguments("'<->'\n'abc''def'")]
    [Arguments("\"a\"\"b\"")]
    [Arguments("CAST(1 AS HUGEINT) << 126")]
    [Arguments("~CAST(0 AS UTINYINT)")]
    [Arguments("<=>")]
    [Arguments("~~~")]
    [Arguments("@2$")]
    [Arguments("^@2$")]
    [Arguments("$10")]
    [Arguments("0")]
    [Arguments("x")]
    public async Task TokenBoundaries(string input)
    {
        var actual = SqlScalarToken.Read(input);
        await Assert.That(actual).IsEqualTo(SqlGrammar.ScalarToken.Match(input).Value);
    }
}
