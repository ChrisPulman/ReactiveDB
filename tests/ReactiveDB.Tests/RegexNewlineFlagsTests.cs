// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks newline options on bounded predicates.</summary>
public sealed class RegexNewlineFlagsTests
{
    /// <summary>Checks newline modes and option precedence.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NewlineModes()
    {
        foreach (var flag in new[] { string.Empty, "m", "n", "p", "sp" })
        {
            await GroupingAssertions.CheckAsync(
                $"SELECT regexp_matches('a\nb','a.b','{flag}'), regexp_full_match('a\nb','a.b','{flag}')",
                [[false, false]]);
        }

        await GroupingAssertions.CheckAsync(
            "SELECT regexp_matches('a\nb','a.b','s'), regexp_full_match('a\nb','a.b','ps'), regexp_matches('A\nB','a.b','si'), regexp_matches('a.b','a.b','ls')",
            [[true, true, true, true]]);
    }

    /// <summary>Checks that the cache includes newline mode and reuses repeated modes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangingModes() => GroupingAssertions.CheckAsync(
        "SELECT regexp_matches('a\nb','a.b',f), regexp_full_match('a\nb','a.b',f) FROM (VALUES ('s'),('s'),('n'),('n'),('s')) t(f)",
        [[true, true], [true, true], [false, false], [false, false], [true, true]]);
}
