// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks position delete applicability and row positions.</summary>
public sealed class IcebergPositionSequenceTests
{
    /// <summary>Applies deletes at the same or a later sequence number as the data file.</summary>
    /// <param name="deleteSequence">Sequence number of the delete file.</param>
    /// <param name="expected">Remaining row identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1L, "0,1,2")]
    [Arguments(2L, "0,2")]
    [Arguments(3L, "0,2")]
    public async Task AppliesDeletesAtOrAfterDataSequence(long deleteSequence, string expected)
    {
        var files = await IcebergPositionFixture.CreateAsync(deleteSequence: deleteSequence);
        await Assert.That(await ReadIdsAsync(files)).IsEqualTo(expected);
    }

    /// <summary>Matches target paths with case sensitivity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoesNotDeleteRowsForDifferentlyCasedPath()
    {
        var files = await IcebergPositionFixture.CreateAsync(target: "DATA");
        await Assert.That(await ReadIdsAsync(files)).IsEqualTo("0,1,2");
    }

    /// <summary>Ignores delete files whose manifest entry is a tombstone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresTombstonedDeleteFile()
    {
        var files = await IcebergPositionFixture.CreateAsync(status: 2);
        await Assert.That(await ReadIdsAsync(files)).IsEqualTo("0,1,2");
    }

    /// <summary>Removes the row at the zero-based position in the data file.</summary>
    /// <param name="position">Deleted row position.</param>
    /// <param name="expected">Remaining row identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, "1,2")]
    [Arguments(1L, "0,2")]
    [Arguments(2L, "0,1")]
    public async Task DeletesAtZeroBasedPosition(long position, string expected)
    {
        var files = await IcebergPositionFixture.CreateAsync(position: position);
        await Assert.That(await ReadIdsAsync(files)).IsEqualTo(expected);
    }

    /// <summary>Reads the fixture and returns row identifiers in file order.</summary>
    /// <param name="files">Resolver contents.</param>
    /// <returns>Comma-separated identifiers.</returns>
    private static async Task<string> ReadIdsAsync(Dictionary<string, byte[]> files)
    {
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var rows = await IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        return string.Join(",", Array.ConvertAll(rows, static row => (int)row["id"]!));
    }
}
