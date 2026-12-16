// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode edit distance functions.</summary>
public sealed class EditDistanceTests
{
    /// <summary>Checks edit and unrestricted transposition distances.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Distances()
    {
        const long two = 2;
        const long three = 3;
        const string sql = "SELECT levenshtein('kitten','sitting'), editdist3('abc','ab'), levenshtein('','abc'), "
            + "levenshtein('abc',''), levenshtein('😀a','😀b'), damerau_levenshtein('CA','ABC'), "
            + "damerau_levenshtein('😀a','a😀'), damerau_levenshtein('','abc'), damerau_levenshtein('abc',''), "
            + "hamming('ab😀','ab😃'), mismatches('abc','abc'), levenshtein(NULL,'a'), hamming('a',NULL)";
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_full_match('kitten','[a-z]+'), levenshtein('kitten','sitting'), regexp_matches('a1','[0-9]')",
            [[true, three, true]]);
        await GroupingAssertions.CheckAsync("SELECT damerau_levenshtein('😃😀😃','😀😃😀')", [[two]]);
        await GroupingAssertions.CheckAsync(sql, [[three, 1L, three, three, 1L, two, 1L, three, three, 1L, 0L, null, null]]);
    }

    /// <summary>Checks long inputs that exceed the stack buffers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongInputs()
    {
        const int size = 256;
        var text = new string('x', size);
        await GroupingAssertions.CheckAsync(
            $"SELECT levenshtein('{text}a','{text}b'), damerau_levenshtein('{text}ab','{text}ba')",
            [[1L, 1L]]);
    }

    /// <summary>Rejects incompatible strings, values and arities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "SELECT hamming('a','ab')", "SELECT levenshtein(1,'a')", "SELECT editdist3('x')", "SELECT hamming('a','b','c')" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
