// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric separators through SQL query entry points.</summary>
public sealed class SqlNumericSeparatorsTests
{
    /// <summary>Projection alias.</summary>
    private const string ValueColumn = "value";

    /// <summary>Evaluates separated numbers with the same values as ordinary literals.</summary>
    /// <param name="literal">Separated numeric spelling.</param>
    /// <param name="plain">Equivalent ordinary spelling.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1_000", "1000")]
    [Arguments("1_2.3_4", "12.34")]
    [Arguments(".1_2", ".12")]
    [Arguments("1_2e+0_1", "12e+01")]
    [Arguments("1_2.3_4E-0_1", "12.34E-01")]
    public async Task EvaluatesNumbers(string literal, string plain)
    {
        var database = new Database();
        var actual = await database.Current.QuerySql($"SELECT {literal} AS value", CancellationToken.None).ToArrayAsync();
        var expected = await database.Current.QuerySql($"SELECT {plain} AS value", CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(expected.Length).IsEqualTo(1);
        await Assert.That(actual[0][ValueColumn]).IsEqualTo(expected[0][ValueColumn]);
    }

    /// <summary>Reports malformed separators at the numeric token's original UTF-16 span.</summary>
    /// <param name="literal">Invalid numeric spelling.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1_")]
    [Arguments("1__2")]
    [Arguments("1_.2")]
    [Arguments("1._2")]
    [Arguments("1e_2")]
    [Arguments("1e+_2")]
    [Arguments("1e2_")]
    public async Task RejectsInvalidSeparators(string literal)
    {
        const int ten = 10;
        const string prefix = "SELECT '😀', ";
        var database = new Database();
        var error = await Assert.That(async () => await database.Current.QuerySql(prefix + literal, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.Code).IsEqualTo("SQL_LEX_NUMBER");
        await Assert.That(diagnostic.Start).IsEqualTo(prefix.Length);
        await Assert.That(diagnostic.Length).IsEqualTo(literal.Length);
        var valid = await database.Current.QuerySql("SELECT 1_0 AS value", CancellationToken.None).ToArrayAsync();
        await Assert.That(valid[0][ValueColumn]).IsEqualTo(ten);
    }

    /// <summary>Leaves identifiers, strings and comments unchanged while normalizing numbers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreservesNonNumericText()
    {
        const int separated = 56;
        await GroupingAssertions.CheckAsync(
            "SELECT '1_2''3_4' AS name_1, 5_6 AS \"number_1\" /* 7_8 /* 9_0 */ */ -- 1_2\n",
            [["1_2'3_4", separated]]);
    }

    /// <summary>Token rows retain spelling and byte offsets for separated numbers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TokenizeRetainsSeparators()
    {
        const long number = 3;
        const long malformed = 18;
        const long identifier = 19;
        await GroupingAssertions.CheckAsync(
            "SELECT start, token_type, word FROM sql_tokenize('é 1_234.5_6e-7_8 1__2')",
            [[0L, "IDENTIFIER", "é"], [number, "NUMBER_LITERAL", "1_234.5_6e-7_8"], [malformed, "NUMBER_LITERAL", "1"], [identifier, "IDENTIFIER", "__2"]]);
    }
}
