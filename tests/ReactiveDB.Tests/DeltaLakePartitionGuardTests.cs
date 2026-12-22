// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partition read arguments and cancellation.</summary>
public sealed class DeltaLakePartitionGuardTests
{
    /// <summary>Fixture type.</summary>
    private const string PartitionType = "string";

    /// <summary>Rejects a null resolver and predicate when the read is requested.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadPartitionsRejectsNullArgumentsSynchronously()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(PartitionType, "a");
        static ValueTask<Stream> Resolve(string _, CancellationToken __) => throw new InvalidOperationException();
        Func<IReadOnlyDictionary<string, object?>, bool> predicate = static _ => true;

        await Assert.That(() => snapshot.ReadPartitionsAsync(null!, predicate, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => snapshot.ReadPartitionsAsync(Resolve, (Func<IReadOnlyDictionary<string, object?>, bool>)null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects null and unknown paths when retrieving partition values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task GetPartitionValuesRejectsInvalidPaths()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(PartitionType, "a");

        await Assert.That(() => snapshot.GetPartitionValues(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => snapshot.GetPartitionValues("missing.parquet")).Throws<KeyNotFoundException>();
    }

    /// <summary>Cancellation stops a partition read before the data resolver is called.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadPartitionsCancelsBeforeOpeningData()
    {
        var snapshot = await DeltaLakeFixture.LoadAsync(PartitionType, "a");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var opened = false;
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            opened = true;
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Data must not be opened after cancellation.");
        }

        Func<IReadOnlyDictionary<string, object?>, bool> predicate = static _ => true;
        var rows = snapshot.ReadPartitionsAsync(Resolve, predicate, cancellation.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(opened).IsFalse();
    }
}
