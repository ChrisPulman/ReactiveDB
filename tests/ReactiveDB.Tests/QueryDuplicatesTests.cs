// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks duplicate equality and ordered representative selection.</summary>
public sealed class QueryDuplicatesTests
{
    /// <summary>Text key with a different storage type.</summary>
    private const string OtherKey = "other";

    /// <summary>Two distinct values.</summary>
    private const int Two = 2;

    /// <summary>Three distinct values.</summary>
    private const int Three = 3;

    /// <summary>Fixture values in the specification example.</summary>
    private const int Five = 5;

    /// <summary>Lower ordered duplicate value.</summary>
    private const int Ten = 10;

    /// <summary>Higher ordered duplicate value.</summary>
    private const int Twenty = 20;

    /// <summary>Distinct value projection.</summary>
    private const string DistinctValue = "SELECT DISTINCT v";

    /// <summary>Ordering by the value column.</summary>
    private const string OrderValue = " ORDER BY v";

    /// <summary>Representative label column.</summary>
    private const string Label = "label";

    /// <summary>Checks the specification's ordered representative and complete-row DISTINCT.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedRepresentativeAndCompleteRow()
    {
        const string input = " FROM (VALUES (1,10),(1,20),(2,5)) t(k,v) ORDER BY v DESC";
        await GroupingAssertions.CheckAsync($"SELECT DISTINCT ON (k) k,v{input}", [[1, Twenty], [Two, Five]]);
        await GroupingAssertions.CheckAsync($"SELECT DISTINCT k,v{input}", [[1, Twenty], [1, Ten], [Two, Five]]);
    }

    /// <summary>Deduplicates equal decimals and nulls for streaming and sorted results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalEqualityAcrossOrdering()
    {
        const string input = " FROM (VALUES (1.0::DECIMAL(8,2)), (1.00::DECIMAL(8,2)), (2.0::DECIMAL(8,2)), (NULL), (NULL)) t(v)";
        var snapshot = new Database().Current;
        var unordered = await snapshot.QuerySql($"{DistinctValue}{input}", CancellationToken.None).ToArrayAsync();
        var ordered = await snapshot.QuerySql($"{DistinctValue}{input}{OrderValue}", CancellationToken.None).ToArrayAsync();
        await Assert.That(unordered.Length).IsEqualTo(Three);
        await Assert.That(ordered.Length).IsEqualTo(Three);
        await Assert.That(ordered[0]["v"]).IsEqualTo(1M);
        await Assert.That(ordered[1]["v"]).IsEqualTo((decimal)Two);
        await Assert.That(ordered[Two]["v"]).IsNull();
    }

    /// <summary>Uses null-safe equality recursively while retaining different nested values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedNullsUseCompleteRowEquality()
    {
        const string input = " FROM (VALUES (struct_pack(a := [NULL,1]), NULL), (struct_pack(a := [NULL,1]), NULL), "
            + "(struct_pack(a := [NULL,2]), NULL), (struct_pack(a := [NULL,1]), 1)) t(k,v)";
        var snapshot = new Database().Current;
        var rows = await snapshot.QuerySql($"SELECT DISTINCT k,v{input}", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        var keys = await snapshot.QuerySql($"SELECT DISTINCT k{input}", CancellationToken.None).ToArrayAsync();
        await Assert.That(keys.Length).IsEqualTo(Two);
    }

    /// <summary>Groups exceptional floating values identically with and without ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptionalFloatingValuesShareKeys()
    {
        const string input = " FROM (VALUES ('NaN'::DOUBLE), ('NaN'::DOUBLE), (0::DOUBLE), (-0.0::DOUBLE), "
            + "('Infinity'::DOUBLE), ('-Infinity'::DOUBLE), (NULL), (NULL)) t(v)";
        var snapshot = new Database().Current;
        var unordered = await snapshot.QuerySql($"{DistinctValue}{input}", CancellationToken.None).ToArrayAsync();
        var ordered = await snapshot.QuerySql($"{DistinctValue}{input}{OrderValue}", CancellationToken.None).ToArrayAsync();
        const int groups = 5;
        await Assert.That(unordered.Length).IsEqualTo(groups);
        await Assert.That(ordered.Length).IsEqualTo(groups);
        var nullCount = 0;
        var nanCount = 0;
        var zeroCount = 0;
        foreach (var row in ordered)
        {
            if (row["v"] is null)
            {
                nullCount++;
            }
            else if (row["v"] is double number && double.IsNaN(number))
            {
                nanCount++;
            }
            else if (row["v"] is double zero && zero == 0D)
            {
                zeroCount++;
            }
        }

        await Assert.That(nullCount).IsEqualTo(1);
        await Assert.That(nanCount).IsEqualTo(1);
        await Assert.That(zeroCount).IsEqualTo(1);
    }

    /// <summary>Collation keys and ordered representatives agree for case and accent variants.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedDistinctAndOrderedRepresentatives()
    {
        const string input = " FROM (VALUES ('é','early',1), ('e','late',2), ('x','other',3), (NULL,'null-low',1), (NULL,'null-high',2)) t(k,label,rank)";
        var snapshot = new Database().Current;
        var distinct = await snapshot.QuerySql($"SELECT DISTINCT k COLLATE noaccent AS value{input} ORDER BY value", CancellationToken.None).ToArrayAsync();
        await Assert.That(distinct.Length).IsEqualTo(Three);
        var selected = await snapshot.QuerySql($"SELECT DISTINCT ON (k COLLATE noaccent) label{input} ORDER BY rank DESC, label", CancellationToken.None).ToArrayAsync();
        await Assert.That(selected.Length).IsEqualTo(Three);
        await Assert.That(selected[0][Label]).IsEqualTo(OtherKey);
        await Assert.That(selected[1][Label]).IsEqualTo("late");
        await Assert.That(selected[Two][Label]).IsEqualTo("null-high");
    }

    /// <summary>Compares mapped byte arrays and BLOB values by identical byte content.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryKeysUseContentForDistinctAndGrouping()
    {
        object?[] input = [new byte[] { 1 }, new byte[] { 1 }, new Blob([1]), new byte[] { 1, 0 }, new byte[] { Two }, null, null];
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static value => value };
        var source = input.ToAsyncEnumerable();
        var distinct = await source.QuerySql("SELECT DISTINCT v FROM data ORDER BY v", columns).ToArrayAsync();
        const int binaryGroups = 4;
        await Assert.That(distinct.Length).IsEqualTo(binaryGroups);
        await Assert.That(((byte[])distinct[0]["v"]!).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[1])).IsTrue();
        await Assert.That(((byte[])distinct[1]["v"]!).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[1, 0])).IsTrue();
        await Assert.That(((byte[])distinct[Two]["v"]!).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[Two])).IsTrue();
        await Assert.That(distinct[Three]["v"]).IsNull();
        var grouped = await source.QuerySql("SELECT v, COUNT(*) AS n FROM data GROUP BY v ORDER BY v", columns).ToArrayAsync();
        await Assert.That(grouped.Length).IsEqualTo(binaryGroups);
        await Assert.That(grouped[0]["n"]).IsEqualTo((long)Three);
        await Assert.That(grouped[1]["n"]).IsEqualTo(1L);
        await Assert.That(grouped[Two]["n"]).IsEqualTo(1L);
        await Assert.That(grouped[Three]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Stored BLOB literals retain content equality in DISTINCT and grouped output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BlobLiteralsUseContentEquality()
    {
        const string input = " FROM (VALUES (BLOB 'a'), (BLOB 'a'), (BLOB 'ab'), (NULL), (NULL)) t(v)";
        var snapshot = new Database().Current;
        var distinct = await snapshot.QuerySql($"{DistinctValue}{input}{OrderValue}", CancellationToken.None).ToArrayAsync();
        var grouped = await snapshot.QuerySql($"SELECT v, COUNT(*) AS n{input} GROUP BY v ORDER BY v", CancellationToken.None).ToArrayAsync();
        await Assert.That(distinct.Length).IsEqualTo(Three);
        await Assert.That(grouped.Length).IsEqualTo(Three);
        await Assert.That(grouped[0]["n"]).IsEqualTo((long)Two);
        await Assert.That(grouped[1]["n"]).IsEqualTo(1L);
        await Assert.That(grouped[Two]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Binary keys never equal nonbinary keys in either operand order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryAndOtherKeysRemainDistinct()
    {
        byte[] bytes = [1];
        await Assert.That(SqlKeyComparer.Equal(bytes, OtherKey, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(OtherKey, bytes, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(bytes, null, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(null, bytes, 0)).IsFalse();
    }
}
