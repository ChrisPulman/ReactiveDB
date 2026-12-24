// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality-delete resource limits and resolver failures.</summary>
public sealed class IcebergEqualityBudgetTests
{
    /// <summary>Rejects a declared equality-delete count beyond the row budget before opening keys or data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadAsync_EqualityCountExceedsBudget_RejectsBeforeOpeningKeys()
    {
        var files = await IcebergEqualityFixture.CreateAsync(count: 1_000_001);
        await Assert.That(async () => await IcebergEqualityFixture.ReadAsync(files).ToArrayAsync()).Throws<InvalidDataException>();

        var opened = new List<string>();
        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var rows = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Open, IcebergEqualityFixture.Resolve, CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(opened.Contains("keys")).IsFalse();
        await Assert.That(opened.Contains("data")).IsFalse();
    }

    /// <summary>Propagates field resolver exceptions before opening a data file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadAsync_FieldResolverThrows_PropagatesBeforeOpeningData()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        var opened = new List<string>();
        var failure = new InvalidOperationException("Field resolution failed.");
        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        IReadOnlyList<string>? Resolve(string path, int fieldId) => throw failure;

        var rows = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Open, Resolve, CancellationToken.None);
        var error = await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(opened.Contains("data")).IsFalse();
    }
}
