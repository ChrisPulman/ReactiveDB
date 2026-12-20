// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Stable identifier projection preserves aliases and nested nulls.</summary>
public sealed class ParquetFieldIdProjectionTests
{
    /// <summary>Fixture alias count.</summary>
    private const int AliasCount = 2;

    /// <summary>Fixture label for renamed.</summary>
    private const string RenamedName = "renamed";

    /// <summary>Fixture label for same_name.</summary>
    private const string SameNameName = "same_name";

    /// <summary>Fixture label for original.</summary>
    private const string OriginalName = "original";

    /// <summary>Fixture label for duplicate_alias.</summary>
    private const string DuplicateAliasName = "duplicate_alias";

    /// <summary>Stable leaf identifier.</summary>
    private const int LeafId = 23;

    /// <summary>Projects renamed fields by identity and preserves null ancestors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsNestedIdentityAndAliases()
    {
        ParquetField[] fields = [ParquetField.Struct(RenamedName, [ParquetField.Scalar("renamed_leaf", typeof(int)).WithFieldId(LeafId)])];
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [RenamedName] = new Dictionary<string, object?> { ["renamed_leaf"] = 1 } },
                new Dictionary<string, object?> { [RenamedName] = null }];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        var first = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [OriginalName] = LeafId }, default).FirstAsync();
        await Assert.That(first[OriginalName]).IsEqualTo(1);
        var actual = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [OriginalName] = LeafId, [DuplicateAliasName] = LeafId }, default).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0].Count).IsEqualTo(AliasCount);
        await Assert.That(actual[0][OriginalName]).IsEqualTo(1);
        await Assert.That(actual[0][DuplicateAliasName]).IsEqualTo(1);
        await Assert.That(actual[1][OriginalName]).IsNull();
        await Assert.That(actual[1][DuplicateAliasName]).IsNull();
        using var cancellation = new CancellationTokenSource();
        var query = Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [OriginalName] = LeafId }, cancellation.Token);
        await using var cursor = query.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Missing identifiers never silently bind by field name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingIdentity()
    {
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [SameNameName] = 1 }];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Scalar(SameNameName, typeof(int))], stream, default);
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [SameNameName] = LeafId }, default).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Empty projections retain source row cardinality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyProjectionRetainsRows()
    {
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["value"] = 1 }];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Scalar("value", typeof(int)).WithFieldId(LeafId)], stream, default);
        var actual = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int>(), default).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0].Count).IsEqualTo(0);
    }
}
