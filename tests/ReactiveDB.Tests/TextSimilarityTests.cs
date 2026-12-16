// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode text similarity.</summary>
public sealed class TextSimilarityTests
{
    /// <summary>Checks identities, absence, cutoffs and null operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Similarity()
    {
        const double three = 3;
        const double two = 2;
        const double bonus = 0.92;
        await GroupingAssertions.CheckAsync(
            "SELECT jaro_similarity('a','a'), jaro_similarity('',''), jaro_similarity('a','b'), "
            + "jaro_similarity('a','a',2), jaro_similarity(NULL,'a'), jaro_similarity('a',NULL), jaro_similarity('a','a',NULL), "
            + "jaccard('ab','bc'), jaccard('😀a','😀b'), jaro_similarity('😀','😃')",
            [[1D, 1D, 0D, 0D, null, null, null, 1D / three, 1D / three, 0D]]);
        await GroupingAssertions.CheckAsync("SELECT jaro_similarity('xabc','abc')", [[((three / (two + two)) + 1 + 1) / three]]);
        await GroupingAssertions.CheckAsync("SELECT jaro_similarity('abc','xabc')", [[((three / (two + two)) + 1 + 1) / three]]);
        foreach (var name in new[] { "jaro_similarity", "jaro_winkler_similarity" })
        {
            var row = await new Database().Current.QuerySql($"SELECT {name}('MARTHA','MARHTA') AS v", CancellationToken.None).SingleAsync();
            const double minimum = 0.94;
            await Assert.That((double)row["v"]!).IsGreaterThan(minimum);
        }

        await GroupingAssertions.CheckAsync(
            "SELECT jaro_winkler_similarity('ab','ac'), jaro_winkler_similarity('abcdx','abcdy'), jaro_similarity('ab','ba'), jaccard('abc','xyz')",
            [[two / three, bonus, 0D, 0D]]);
    }

    /// <summary>Checks odd mismatch counts, mixed alphabets and long inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Alignment()
    {
        const int length = 256;
        const double expected = 0.9444444444444445;
        const double half = 0.5;
        var text = new string('x', length);
        await GroupingAssertions.CheckAsync(
            $"SELECT jaro_similarity('abcdef','bcadef'), jaccard('a','a😀'), jaro_similarity('{text}','y')",
            [[expected, half, 0D]]);
    }

    /// <summary>Rejects invalid arity and empty Jaccard operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT jaro_similarity('a')",
            "SELECT jaro_winkler_similarity('a','b',0,1)",
            "SELECT jaccard('a','b',0)",
            "SELECT jaccard('','a')",
            "SELECT jaccard('a','')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
