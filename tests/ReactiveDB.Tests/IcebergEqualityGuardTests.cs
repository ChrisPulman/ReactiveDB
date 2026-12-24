// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed and unsupported equality-delete metadata.</summary>
public sealed class IcebergEqualityGuardTests
{
    /// <summary>Rejects equality files whose declared count differs from their records.</summary>
    /// <param name="count">The declared record count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(2L)]
    public async Task IncorrectRecordCount_IsRejected(long count)
    {
        var files = await IcebergEqualityFixture.CreateAsync(count: count);
        await Assert.That(async () => await ConsumeAsync(IcebergEqualityFixture.ReadAsync(files))).Throws<FormatException>();
    }

    /// <summary>Rejects an equality field that the field resolver cannot resolve.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnknownField_IsRejected()
    {
        const int unknown = 9;
        var files = await IcebergEqualityFixture.CreateAsync(ids: [unknown]);
        await Assert.That(async () => await ConsumeAsync(IcebergEqualityFixture.ReadAsync(files))).Throws<FormatException>();
    }

    /// <summary>Rejects repeated equality field identifiers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DuplicateField_IsRejected()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: [1, 1]);
        await Assert.That(async () => await ConsumeAsync(IcebergEqualityFixture.ReadAsync(files))).Throws<FormatException>();
    }

    /// <summary>Rejects an equality delete without field identifiers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyFields_AreRejected()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: []);
        await Assert.That(async () => await ConsumeAsync(IcebergEqualityFixture.ReadAsync(files))).Throws<FormatException>();
    }

    /// <summary>Rejects a negative equality field identifier.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NegativeField_IsRejected()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: [-1]);
        await Assert.That(async () => await ConsumeAsync(IcebergEqualityFixture.ReadAsync(files))).Throws<FormatException>();
    }

    /// <summary>Rejects equality deletes when no field resolver was provided.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingFieldResolver_IsUnsupported()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var rows = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None);
        await Assert.That(async () => await ConsumeAsync(rows)).Throws<NotSupportedException>();
    }

    /// <summary>Enumerates rows to trigger deferred validation.</summary>
    /// <param name="rows">The rows to read.</param>
    /// <returns>A task representing enumeration.</returns>
    private static async Task ConsumeAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        await foreach (var row in rows)
        {
            _ = row;
        }
    }
}
