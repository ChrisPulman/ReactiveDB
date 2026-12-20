// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies explicit casts to tuple and tagged union types.</summary>
public sealed class SqlTaggedCastsTests
{
    /// <summary>Result column label.</summary>
    private const string Result = "result";

    /// <summary>Expected converted integer.</summary>
    private const int ExpectedNumber = 42;

    /// <summary>Expected number of tuple fields.</summary>
    private const int PairLength = 2;

    /// <summary>Converts tuple fields for both strict and tolerant casts.</summary>
    /// <param name="cast">Cast function name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST")]
    [Arguments("TRY_CAST")]
    public async Task TupleFieldsAreConverted(string cast)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT {cast}(ROW('42', 'text') AS TUPLE(INTEGER, VARCHAR)) AS result",
            CancellationToken.None).SingleAsync();
        var tuple = (IReadOnlyList<object?>)row[Result]!;
        await Assert.That(tuple.Count).IsEqualTo(PairLength);
        await Assert.That(tuple[0]).IsEqualTo(ExpectedNumber);
        await Assert.That(tuple[1]).IsEqualTo("text");
    }

    /// <summary>Converts an active union member and preserves the declared tag spelling.</summary>
    /// <param name="cast">Cast function name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST")]
    [Arguments("TRY_CAST")]
    public async Task UnionMemberIsConverted(string cast)
    {
        var sql = $"SELECT UNION_TAG(item) AS tag, UNION_EXTRACT(item, 'i') AS result FROM (SELECT {cast}(UNION_VALUE(i := '42') AS UNION(I INTEGER, s VARCHAR)) AS item) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["tag"]).IsEqualTo("I");
        await Assert.That(row[Result]).IsEqualTo(ExpectedNumber);
    }

    /// <summary>Distinguishes a null union from a union with a null member.</summary>
    /// <param name="cast">Cast function name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST")]
    [Arguments("TRY_CAST")]
    public async Task NullValuesRetainTheirMeaning(string cast)
    {
        var sql = $"SELECT {cast}(NULL AS TUPLE(INTEGER, VARCHAR)) AS pair, "
            + $"UNION_TAG({cast}(NULL AS UNION(i INTEGER, s VARCHAR))) AS missing, "
            + $"UNION_TAG({cast}(UNION_VALUE(i := NULL) AS UNION(i INTEGER, s VARCHAR))) AS active, "
            + $"UNION_EXTRACT({cast}(UNION_VALUE(i := NULL) AS UNION(i INTEGER, s VARCHAR)), 'i') AS member";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["pair"]).IsNull();
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["active"]).IsEqualTo("i");
        await Assert.That(row["member"]).IsNull();
    }

    /// <summary>Rejects invalid composites or nulls the entire value for tolerant casts.</summary>
    /// <param name="input">Source expression.</param>
    /// <param name="target">Target type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ROW('bad', 'text')", "TUPLE(INTEGER, VARCHAR)")]
    [Arguments("ROW('1')", "TUPLE(INTEGER, VARCHAR)")]
    [Arguments("ROW('1', 'text', 'extra')", "TUPLE(INTEGER, VARCHAR)")]
    [Arguments("UNION_VALUE(i := 'bad')", "UNION(i INTEGER, s VARCHAR)")]
    [Arguments("UNION_VALUE(other := '1')", "UNION(i INTEGER, s VARCHAR)")]
    public async Task InvalidCompositeIsRejectedOrNull(string input, string target)
    {
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"SELECT TRY_CAST({input} AS {target}) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
        await Assert.That(async () => await snapshot.QuerySql(
            $"SELECT CAST({input} AS {target}) AS result",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
