// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive list element declarations before execution.</summary>
public sealed class ListInferenceTests
{
    /// <summary>Column under test.</summary>
    private const string ColumnName = "column_type";

    /// <summary>Reconciles signed and unsigned element declarations recursively.</summary>
    /// <param name="expression">List expression.</param>
    /// <param name="expected">Expected declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[1::BIGINT, 1::UBIGINT]", "HUGEINT[]")]
    [Arguments("[1::UBIGINT, 1::BIGINT]", "HUGEINT[]")]
    [Arguments("[NULL, 1::BIGINT, 1::UBIGINT]", "HUGEINT[]")]
    [Arguments("[url_decode('a')]", "VARCHAR[]")]
    [Arguments("[[1::BIGINT], [1::UBIGINT]]", "HUGEINT[][]")]
    [Arguments("[[[1::BIGINT]], [[1::UBIGINT]]]", "HUGEINT[][][]")]
    public async Task DeclaredElements(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"DESCRIBE SELECT {expression} AS v", CancellationToken.None).SingleAsync();
        await Assert.That(row[ColumnName]).IsEqualTo(expected);
    }

    /// <summary>Leaves the declaration unknown when no lossless common type exists.</summary>
    /// <param name="expression">Elements with unrelated or unknown declarations.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[1::BIGINT, 'x'::VARCHAR]")]
    public async Task UnknownElements(string expression)
    {
        var row = await new Database().Current.QuerySql($"DESCRIBE SELECT {expression} AS v", CancellationToken.None).SingleAsync();
        await Assert.That(row[ColumnName]).IsNull();
    }

    /// <summary>Retains list declarations when union branches produce no rows.</summary>
    /// <param name="query">Empty union query.</param>
    /// <param name="expected">Expected declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT [1::BIGINT, 1::UBIGINT] AS v WHERE FALSE UNION ALL SELECT [1::BIGINT] AS v WHERE FALSE", "HUGEINT[]")]
    [Arguments("SELECT [[1::BIGINT], [1::UBIGINT]] AS v WHERE FALSE UNION ALL SELECT [[1::BIGINT]] AS v WHERE FALSE", "HUGEINT[][]")]
    public async Task EmptyUnionBranches(string query, string expected)
    {
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"DESCRIBE {query}", CancellationToken.None).SingleAsync();
        await Assert.That(row[ColumnName]).IsEqualTo(expected);
        await Assert.That(await snapshot.QuerySql(query, CancellationToken.None).AnyAsync()).IsFalse();
    }

    /// <summary>Uses declared parameter casts in prepared list metadata on repeated bindings.</summary>
    /// <param name="expression">Prepared list expression.</param>
    /// <param name="expected">Expected declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[?::BIGINT, ?::UBIGINT]", "HUGEINT[]")]
    [Arguments("[[?::BIGINT], [?::UBIGINT]]", "HUGEINT[][]")]
    public async Task PreparedDeclarations(string expression, string expected)
    {
        var template = SqlParameters.Prepare($"SELECT typeof({expression}) AS {ColumnName}");
        var snapshot = new Database().Current;
        var first = await template.Bind(1L, 1UL).Query(snapshot, CancellationToken.None).SingleAsync();
        var repeated = await template.Bind(long.MinValue, ulong.MaxValue).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(first[ColumnName]).IsEqualTo(expected);
        await Assert.That(repeated[ColumnName]).IsEqualTo(expected);
    }
}
