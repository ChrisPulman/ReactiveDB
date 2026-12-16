// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal SQL text predicates.</summary>
public class TextFunctionTests
{
    /// <summary>Reusable scalar input.</summary>
    private static readonly int[] Input = [0];

    /// <summary>Checks matches, empty strings, Unicode and null operands.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task Predicates()
    {
        foreach (var name in new[] { "starts_with", "ends_with", "contains" })
        {
            foreach (var pair in new[] { ("'😀'", "'😀'", (object?)true), ("'A'", "'a'", false), ("''", "''", true), ("NULL", "'a'", null), ("'a'", "NULL", null) })
            {
                var row = await Input.ToAsyncEnumerable().QuerySql($"SELECT {name}({pair.Item1}, {pair.Item2}) AS result", new Dictionary<string, Func<int, object?>>()).SingleAsync();
                await Assert.That(row["result"]).IsEqualTo(pair.Item3);
            }

            await Assert.That(async () => await Input.ToAsyncEnumerable().QuerySql($"SELECT {name}('a')", new Dictionary<string, Func<int, object?>>()).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
