// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL scalar expressions against an empty database.</summary>
public sealed class SqlScalarTests
{
    /// <summary>Projected magnitude column.</summary>
    private const string MagnitudeColumn = "magnitude";

    /// <summary>Projected trimmed column.</summary>
    private const string TrimmedColumn = "trimmed";

    /// <summary>The expected Unicode code point count.</summary>
    private const long ThreeCodePoints = 3L;

    /// <summary>The expected length of the padded source value.</summary>
    private const long FourCodePoints = 4L;

    /// <summary>The expected absolute integer value.</summary>
    private const int PositiveValue = 42;

    /// <summary>The expected number of source rows.</summary>
    private const int TwoRows = 2;

    /// <summary>Evaluates text functions and counts Unicode code points.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TextFunctionsEvaluateLiterals()
    {
        const string sql = "SELECT LOWER('HeLLo') AS lower_value, UPPER('HeLLo') AS upper_value, TRIM('  hello  ') AS trimmed, LENGTH('a\U0001F600b') AS size";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["lower_value"]).IsEqualTo("hello");
        await Assert.That(rows[0]["upper_value"]).IsEqualTo("HELLO");
        await Assert.That(rows[0][TrimmedColumn]).IsEqualTo("hello");
        await Assert.That(rows[0]["size"]).IsEqualTo(ThreeCodePoints);
        await Assert.That(rows[0]["size"]).IsTypeOf<long>();
    }

    /// <summary>Applies scalar functions to each value and propagates nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TextFunctionsEvaluateSourceRows()
    {
        const string sql = "SELECT LOWER(x) AS lowered, UPPER(x) AS uppered, LENGTH(x) AS size, TRIM(x) AS trimmed FROM (VALUES (' Ab '), (NULL)) AS t(x)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That(rows[0]["lowered"]).IsEqualTo(" ab ");
        await Assert.That(rows[0]["uppered"]).IsEqualTo(" AB ");
        await Assert.That(rows[0]["size"]).IsEqualTo(FourCodePoints);
        await Assert.That(rows[0][TrimmedColumn]).IsEqualTo("Ab");
        await Assert.That(rows[1]["lowered"]).IsNull();
        await Assert.That(rows[1]["uppered"]).IsNull();
        await Assert.That(rows[1]["size"]).IsNull();
        await Assert.That(rows[1][TrimmedColumn]).IsNull();
    }

    /// <summary>Distinguishes null handling of CONCAT and the concatenation operator.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcatenationHandlesNulls()
    {
        const string sql = "SELECT CONCAT('a', NULL, 'b') AS joined, CONCAT(NULL, NULL) AS empty_value, 'a' || 'b' AS combined, 'a' || NULL AS missing";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["joined"]).IsEqualTo("ab");
        await Assert.That(rows[0]["empty_value"]).IsEqualTo(string.Empty);
        await Assert.That(rows[0]["combined"]).IsEqualTo("ab");
        await Assert.That(rows[0]["missing"]).IsNull();
    }

    /// <summary>Combines functions and applies null selection to literals.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedFunctionsAndNullSelectionEvaluateLiterals()
    {
        const string sql =
            "SELECT UPPER(TRIM('  hi  ')) AS nested, ABS(-42) AS magnitude, COALESCE(NULL, 'first', 'second') AS chosen, NULLIF('same', 'same') AS missing, NULLIF('left', 'right') AS kept";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["nested"]).IsEqualTo("HI");
        await Assert.That(rows[0][MagnitudeColumn]).IsEqualTo(PositiveValue);
        await Assert.That(rows[0]["chosen"]).IsEqualTo("first");
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0]["kept"]).IsEqualTo("left");
    }

    /// <summary>Evaluates nested expressions and null selection for source rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedFunctionsAndNullSelectionEvaluateSourceRows()
    {
        const string sql =
            "SELECT UPPER(TRIM(COALESCE(x, ' fallback '))) AS result, NULLIF(x, 'a') AS different, CONCAT('[', x, ']') AS wrapped, x || '!' AS suffixed FROM (VALUES ('a'), (NULL)) AS t(x)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That(rows[0]["result"]).IsEqualTo("A");
        await Assert.That(rows[0]["different"]).IsNull();
        await Assert.That(rows[0]["wrapped"]).IsEqualTo("[a]");
        await Assert.That(rows[0]["suffixed"]).IsEqualTo("a!");
        await Assert.That(rows[1]["result"]).IsEqualTo("FALLBACK");
        await Assert.That(rows[1]["different"]).IsNull();
        await Assert.That(rows[1]["wrapped"]).IsEqualTo("[]");
        await Assert.That(rows[1]["suffixed"]).IsNull();
    }

    /// <summary>Applies ABS to numeric source values and preserves null.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AbsoluteValueEvaluatesSourceRows()
    {
        const string sql = "SELECT ABS(x) AS magnitude FROM (VALUES (-42), (NULL)) AS t(x)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That(rows[0][MagnitudeColumn]).IsEqualTo(PositiveValue);
        await Assert.That(rows[1][MagnitudeColumn]).IsNull();
    }

    /// <summary>Rejects unknown functions and incorrect argument counts.</summary>
    /// <param name="sql">The invalid query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT CASE WHEN TRUE THEN 1")]
    [Arguments("SELECT CASE 1 ELSE 0 END")]
    [Arguments("SELECT CASE WHEN 1 = 1 ELSE 0 END")]
    [Arguments("SELECT CASE WHEN TRUE THEN 1 ELSE 2 ELSE 3 END")]
    [Arguments("SELECT IF(TRUE, 1)")]
    [Arguments("SELECT IF(TRUE, 1, 2, 3)")]
    [Arguments("SELECT IF(, 1, 2)")]
    [Arguments("SELECT LOWER() AS value")]
    [Arguments("SELECT UPPER('a', 'b') AS value")]
    [Arguments("SELECT LENGTH() AS value")]
    [Arguments("SELECT TRIM('a', 'b', 'c') AS value")]
    [Arguments("SELECT ABS() AS value")]
    [Arguments("SELECT COALESCE() AS value")]
    [Arguments("SELECT NULLIF('a') AS value")]
    [Arguments("SELECT NULLIF('a', 'b', 'c') AS value")]
    [Arguments("SELECT UNKNOWN_FUNCTION('a') AS value")]
    public async Task InvalidFunctionThrowsFormatException(string sql) =>
        await Assert.That(async () => await ReadRowsAsync(sql)).Throws<FormatException>();

    /// <summary>Reads all query rows without using LINQ.</summary>
    /// <param name="sql">The SQL query.</param>
    /// <returns>The query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
