// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collisions between partition and physical Parquet columns.</summary>
public sealed class DeltaLakePartitionCollisionTests
{
    /// <summary>Immutable nested records and their null ancestors survive partition restoration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RestoresNestedRecords()
    {
        const string group = "payload";
        const string leaf = "reading";
        var snapshot = await DeltaLakeFixture.LoadAsync("string", "west");
        ParquetField[] fields = [ParquetField.Struct(group, [ParquetField.Scalar(leaf, typeof(int))])];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [group] = new Dictionary<string, object?> { [leaf] = 1 } },
            new Dictionary<string, object?> { [group] = null },
        ];
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, CancellationToken.None);
        var bytes = output.ToArray();
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
        }

        var actual = await snapshot.ReadAsync(Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0]["p"]).IsEqualTo("west");
        await Assert.That(((IReadOnlyDictionary<string, object?>)actual[0][group]!)[leaf]).IsEqualTo(1);
        await Assert.That(actual[1][group]).IsNull();
        await Assert.That(actual[1]["p"]).IsEqualTo("west");
    }

    /// <summary>Rejects a duplicate partition field, including a case-only spelling difference, and disposes the resolved stream.</summary>
    /// <param name="physicalColumn">Physical Parquet column name that collides with the partition field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("p")]
    [Arguments("P")]
    public async Task ReadAsync_PhysicalPartitionCollision_ThrowsAndDisposes(string physicalColumn)
    {
        var snapshot = await DeltaLakeFixture.LoadAsync("string", "log");
        await using var output = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [physicalColumn] = "physical" }];
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [physicalColumn] = typeof(string) }, output, CancellationToken.None);
        var input = new MemoryStream(output.ToArray(), false);
        var paths = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            paths.Add(path);
            return ValueTask.FromResult<Stream>(input);
        }

        await Assert.That(async () => await snapshot.ReadAsync(Resolve, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(paths.Count).IsEqualTo(1);
        await Assert.That(paths[0]).IsEqualTo("a.parquet");
        await Assert.That(input.CanRead).IsFalse();
    }
}
