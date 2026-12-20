// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies atomic table publication for Parquet identifier projections.</summary>
public sealed class ParquetProjectedImportTests
{
    /// <summary>Stable identifier of the renamed key column.</summary>
    private const int KeyId = 31;

    /// <summary>Application-facing key alias.</summary>
    private const string Alias = "sensor";

    /// <summary>First sensor key.</summary>
    private const int First = 17;

    /// <summary>Final sensor key.</summary>
    private const int Last = 29;

    /// <summary>Maps the application alias to the physical field identifier.</summary>
    private static readonly Dictionary<string, int> Projection = new() { [Alias] = KeyId };

    /// <summary>Publishes the keys under the requested alias in a single version.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ImportsAliasedKeys()
    {
        var table = new Table<int, int>(static key => key);
        await using var source = new MemoryStream();
        var limits = await WriteSensorsAsync(source);
        var version = await table.InsertParquetByFieldIdAsync(source, Projection, limits, Project, CancellationToken.None);
        await Assert.That(version).IsEqualTo(1L);
        await Assert.That(table.Version).IsEqualTo(version);
        await Assert.That(table.Current.Rows[First]).IsEqualTo(First);
        await Assert.That(table.Current.Rows[Last]).IsEqualTo(Last);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Rejects the final conflicting key without committing the first.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesSnapshotOnLateConflict()
    {
        var table = new Table<int, int>(static key => key);
        _ = await table.InsertAsync([Last]);
        var original = table.Current;
        await using var source = new MemoryStream();
        var limits = await WriteSensorsAsync(source);
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(source, Projection, limits, Project, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(table.Current).IsSameReferenceAs(original);
        await Assert.That(table.Current.Rows.ContainsKey(First)).IsFalse();
    }

    /// <summary>Stops before mapping a second row when the first projection cancels.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelsDuringProjection()
    {
        using var cancellation = new CancellationTokenSource();
        var table = new Table<int, int>(static key => key);
        var original = table.Current;
        await using var source = new MemoryStream();
        var limits = await WriteSensorsAsync(source);
        var calls = 0;
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(
            source,
            Projection,
            limits,
            row =>
            {
                calls++;
                cancellation.Cancel();
                return Project(row);
            },
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(table.Current).IsSameReferenceAs(original);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Propagates a late projection error and discards earlier staged keys.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsFailedProjection()
    {
        var table = new Table<int, int>(static key => key);
        var original = table.Current;
        await using var source = new MemoryStream();
        var limits = await WriteSensorsAsync(source);
        var calls = 0;
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(
            source,
            Projection,
            limits,
            row =>
            {
                calls++;
                var key = Project(row);
                return key == Last ? throw new InvalidOperationException("Invalid sensor.") : key;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        const int attempts = 2;
        await Assert.That(calls).IsEqualTo(attempts);
        await Assert.That(table.Current).IsSameReferenceAs(original);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Writes two keys under a physical name different from the projection alias.</summary>
    /// <param name="source">Caller-owned file storage.</param>
    /// <returns>Input limits for the fixture.</returns>
    private static async Task<ParquetReadLimits> WriteSensorsAsync(MemoryStream source)
    {
        const string physical = "device";
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [physical] = First }, new Dictionary<string, object?> { [physical] = Last }];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Scalar(physical, typeof(int)).WithFieldId(KeyId)], source, default);
        source.Position = 0;
        return new(source.Length, rows.Length, long.MaxValue, long.MaxValue);
    }

    /// <summary>Extracts the key by application alias.</summary>
    /// <param name="row">Projected row.</param>
    /// <returns>The sensor key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Project(IReadOnlyDictionary<string, object?> row) => (int)row[Alias]!;
}
