// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whitespace and literal boundaries for window null modifiers.</summary>
public sealed class WindowNullSuffixTests
{
    /// <summary>Words shared by modifier and identifier checks.</summary>
    private const string ModifierWords = "IGNORE NULLS";

    /// <summary>Recognizes case insensitive modifiers separated by whitespace.</summary>
    /// <param name="modifier">Null modifier.</param>
    /// <param name="expected">Expected preceding value.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments(" ignore\tNULLS", 7)]
    [Arguments("\tRESPECT\nNULLS", null)]
    public async Task RecognizesModifiers(string modifier, int? expected)
    {
        var sql = $"SELECT LAG(v{modifier}) OVER (ORDER BY id) AS result FROM (VALUES (1, 7), (2, NULL), (3, 9)) t(id, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[2]["result"]).IsEqualTo(expected);
    }

    /// <summary>Modifier words inside literals remain values.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task PreservesLiteral()
    {
        var rows = await new Database().Current.QuerySql("SELECT FIRST_VALUE('IGNORE NULLS') OVER () AS result", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["result"]).IsEqualTo(ModifierWords);
    }

    /// <summary>Rejects modifiers lacking required word boundaries.</summary>
    /// <param name="argument">Malformed argument.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("v IGNORENULLS")]
    [Arguments("v UNKNOWN NULLS")]
    public async Task RejectsMalformedModifiers(string argument)
    {
        var sql = $"SELECT LAG({argument}) OVER () AS result FROM (VALUES (7)) t(v)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Bare identifier words do not become modifiers.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task PreservesIdentifierBoundaries()
    {
        const int bareValue = 7;
        await Assert.That(SqlWindowNullTreatment.Parse(ModifierWords, out _)).IsEqualTo(-1);
        await Assert.That(SqlWindowNullTreatment.Parse("NULLS", out _)).IsEqualTo(-1);
        await Assert.That(SqlWindowNullTreatment.Parse("\"IGNORE NULLS\"", out _)).IsEqualTo(-1);
        var columns = new Dictionary<string, Func<int, object?>> { ["NULLS"] = static _ => bareValue };
        var row = await AsyncEnumerable.Range(1, 1).QuerySql(
            "SELECT FIRST_VALUE(NULLS) OVER () AS bare FROM input",
            columns,
            CancellationToken.None).SingleAsync();
        await Assert.That(row["bare"]).IsEqualTo(bareValue);
    }
}
