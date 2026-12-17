// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises scalar wildcard projections and predicates.</summary>
public sealed class SqlGlobTests
{
    /// <summary>Checks wildcard, class, escape, case and unknown semantics.</summary>
    /// <param name="expression">Expression evaluated in both contexts.</param>
    /// <param name="expected">Expected SQL Boolean, including unknown.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("'best.txt' GLOB '*.txt'", true)]
    [Arguments("'best.txt' ~~~ '????.txt'", true)]
    [Arguments("'best.txt' GLOB '?.txt'", false)]
    [Arguments("'best.txt' GLOB '[abc]est.txt'", true)]
    [Arguments("'best.txt' GLOB '[a-z]est.txt'", true)]
    [Arguments("'Best.txt' GLOB '[a-z]est.txt'", false)]
    [Arguments("'Best.txt' GLOB '[a-zA-Z]est.txt'", true)]
    [Arguments("'Best.txt' GLOB '[!a-zA-Z]est.txt'", false)]
    [Arguments("'z' GLOB '[!abc]'", true)]
    [Arguments("'^' GLOB '[^abc]'", true)]
    [Arguments("'a' GLOB '[^abc]'", true)]
    [Arguments("'z' GLOB '[^abc]'", false)]
    [Arguments("']' GLOB '[]]'", true)]
    [Arguments("'[' GLOB '[[]'", true)]
    [Arguments("'-' GLOB '[a-]'", true)]
    [Arguments(@"'a*b' GLOB 'a\*b'", true)]
    [Arguments(@"'a?b' GLOB 'a\?b'", true)]
    [Arguments(@"'n' GLOB '\n'", true)]
    [Arguments(@"'\' GLOB '[\]'", true)]
    [Arguments("'b' GLOB '[a-c]'", true)]
    [Arguments("'abc' GLOB 'a*'", true)]
    [Arguments("'abc' GLOB 'b*'", false)]
    [Arguments("'' GLOB '*'", true)]
    [Arguments("'' GLOB ''", true)]
    [Arguments("'a' GLOB ''", false)]
    [Arguments("'ab' GLOB 'a'", false)]
    [Arguments("'ab' GLOB '*a'", false)]
    [Arguments("'a' GLOB '**a**'", true)]
    [Arguments("'a\nb' GLOB 'a?b'", true)]
    [Arguments("'abc' GLOB '['", false)]
    [Arguments("'abc' GLOB '[!'", false)]
    [Arguments("'abc' GLOB '[]'", false)]
    [Arguments("'abc' GLOB '[z-a]'", false)]
    [Arguments(@"'abc' GLOB '\'", false)]
    [Arguments("'😀' GLOB '?'", true)]
    [Arguments("'😀' GLOB '[😀-🙏]'", true)]
    [Arguments("'😇x' GLOB '*[😀-🙏]x'", true)]
    [Arguments("'é' GLOB '[a-z]'", false)]
    [Arguments("'z' GLOB '*[a-c]'", false)]
    [Arguments("'b' GLOB '[!a-c]'", false)]
    [Arguments("'x' GLOB '[!a-c]'", true)]
    [Arguments("']' GLOB '[!]]'", false)]
    [Arguments("'a' GLOB 'a*'", true)]
    [Arguments("'x' GLOB '[a-'", false)]
    [Arguments("NOT 'a' GLOB 'b'", true)]
    [Arguments("'a' NOT GLOB 'b'", true)]
    [Arguments("NULL GLOB '*'", null)]
    [Arguments("'a' GLOB NULL", null)]
    [Arguments("NULL NOT GLOB '*'", null)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Matches(string expression, bool? expected) => Verify(expression, expected);

    /// <summary>Checks projections and filters using the same expression.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test task.</returns>
    private static async Task Verify(string expression, bool? expected)
    {
        var count = 0;
        await foreach (var row in new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None))
        {
            await Assert.That((bool?)row["result"]).IsEqualTo(expected);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
        count = 0;
        await foreach (var row in new Database().Current.QuerySql($"SELECT 1 WHERE {expression}", CancellationToken.None))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(expected == true ? 1 : 0);
    }
}
