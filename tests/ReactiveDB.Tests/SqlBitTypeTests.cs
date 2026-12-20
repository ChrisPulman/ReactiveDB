// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed bit logical type metadata and set reconciliation.</summary>
public sealed class SqlBitTypeTests
{
    /// <summary>Raw binary input with seven leading zeroes.</summary>
    private static readonly byte[] BinaryInput = [1];

    /// <summary>Checks alias normalization and runtime scalar inference.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Metadata()
    {
        await Assert.That(SqlBitConversion.Convert(BinaryInput)).IsEqualTo(BitString.Parse("00000001"));
        var type = SqlLogicalType.Parse("BITSTRING[]");
        await Assert.That(type.Name).IsEqualTo("BIT[]");
        await Assert.That(type.Children[0].BaseName).IsEqualTo("BIT");
        SqlInferredType inferred = default;
        inferred.Observe(BitString.Parse("101"), 0);
        await Assert.That(inferred.Declaration()).IsEqualTo("BIT");
        await Assert.That(SqlInferredType.IsScalar(BitString.Parse(string.Empty))).IsTrue();
        await Assert.That(SqlSetType.Common("BIT", "BIT")).IsEqualTo("BIT");
        await Assert.That(SqlSetType.Common("INTEGER", "BIT")).IsNull();
        await Assert.That(SqlSetType.Common("BIT", "BITSTRING")).IsEqualTo("BIT");
        await Assert.That(SqlSetType.Common("BIT", "INTEGER")).IsNull();
    }

    /// <summary>Checks cast inspection and union result metadata.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task QueryInspection()
    {
        const string sql = "SELECT TYPEOF(CAST('101' AS BIT)) AS kind, PG_TYPEOF(CAST(NULL AS BITSTRING)) AS lower_kind, GET_TYPE(CAST('1' AS BITSTRING)) AS descriptor";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["kind"]).IsEqualTo("BIT");
        await Assert.That(row["lower_kind"]).IsEqualTo("bit");
        await Assert.That(row["descriptor"]).IsEqualTo(SqlLogicalType.Parse("BIT"));
        const string unionSql = "SELECT TYPEOF(value) AS kind FROM (SELECT CAST('1' AS BIT) AS value UNION ALL SELECT CAST('01' AS BITSTRING) AS value) AS bits";
        var rows = await new Database().Current.QuerySql(unionSql, CancellationToken.None).ToListAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Count).IsEqualTo(expectedRows);
        foreach (var item in rows)
        {
            await Assert.That(item["kind"]).IsEqualTo("BIT");
        }
    }
}
