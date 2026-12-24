// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid and unsupported Iceberg position-delete metadata.</summary>
public sealed class IcebergPositionGuardTests
{
    /// <summary>Equality deletes are not supported and must fail before data is opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualityDeletes_AreUnsupported()
    {
        var files = await IcebergPositionFixture.CreateAsync(content: 2);
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var rows = IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, Resolve, CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<NotSupportedException>();
        await Assert.That(opened.Contains("data")).IsFalse();
    }

    /// <summary>Rejects malformed delete descriptors and records before opening a data file.</summary>
    /// <param name="invalid">The malformed field or count.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown fixture defect.</exception>
    [Test]
    [Arguments("content")]
    [Arguments("status")]
    [Arguments("position")]
    [Arguments("target")]
    [Arguments("count-too-small")]
    [Arguments("count-too-large")]
    [Arguments("sequence")]
    public async Task MalformedDeletes_AreRejectedBeforeOpeningData(string invalid)
    {
        var files = invalid switch
        {
            "content" => await IcebergPositionFixture.CreateAsync(content: 0),
            "status" => await IcebergPositionFixture.CreateAsync(status: 3),
            "position" => await IcebergPositionFixture.CreateAsync(position: -1),
            "target" => await IcebergPositionFixture.CreateAsync(target: string.Empty),
            "count-too-small" => await IcebergPositionFixture.CreateAsync(count: 0),
            "count-too-large" => await IcebergPositionFixture.CreateAsync(count: 2),
            "sequence" => await IcebergPositionFixture.CreateAsync(deleteSequence: -1),
            _ => throw new ArgumentOutOfRangeException(nameof(invalid)),
        };
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var rows = IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, Resolve, CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<FormatException>();
        await Assert.That(opened.Contains("data")).IsFalse();
    }

    /// <summary>The descriptor-only API continues to reject delete manifests.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DataFileDescriptors_RejectDeleteManifest()
    {
        var files = await IcebergPositionFixture.CreateAsync();
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var descriptors = IcebergTable.ReadDataFilesAsync(IcebergPositionFixture.Snapshot, Resolve, CancellationToken.None);
        await Assert.That(async () => await descriptors.ToArrayAsync()).Throws<NotSupportedException>();
        await Assert.That(opened.Contains("data")).IsFalse();
    }

    /// <summary>Invalid delete containers must fail before data scanning begins.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorruptPositionFileFailsBeforeData()
    {
        var files = await IcebergPositionFixture.CreateAsync();
        files["positions"] = "invalid"u8.ToArray();
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var rows = IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, Resolve, CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(opened.Contains("data")).IsFalse();
    }
}
