// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Iceberg manifest format validation and data-file dispatch.</summary>
public sealed class IcebergFormatGuardTests
{
    /// <summary>Number of rows in the valid Avro and Parquet fixtures.</summary>
    private const long RowCount = 2;

    /// <summary>Rejects an empty format as a malformed manifest field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyFormat_IsMalformed()
    {
        var files = await IcebergMixedFixture.FilesAsync(("input.data", string.Empty, [], 0));
        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Whitespace and unknown names are unsupported, rather than inferred from a file extension.</summary>
    /// <param name="format">Unsupported manifest format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" ")]
    [Arguments("\t")]
    [Arguments(" AVRO ")]
    [Arguments("CSV")]
    public async Task UnsupportedFormat_DoesNotInferFromPath(string format)
    {
        var payload = await IcebergMixedFixture.AvroAsync(AvroCodec.None);
        var files = await IcebergMixedFixture.FilesAsync(("valid.avro", format, payload, RowCount));
        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>A manifest declaring ORC does not fall back to Avro for a valid Avro file or its extension.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredOrc_RejectsAvroPayload()
    {
        var payload = await IcebergMixedFixture.AvroAsync(AvroCodec.None);
        var files = await IcebergMixedFixture.FilesAsync(("valid.avro", "ORC", payload, RowCount));
        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>A manifest declaring Avro does not fall back to Parquet for a valid Parquet file or its extension.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredAvro_RejectsParquetPayload()
    {
        var payload = await IcebergMixedFixture.ParquetAsync();
        var files = await IcebergMixedFixture.FilesAsync(("valid.parquet", "AVRO", payload, RowCount));
        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects repeated live paths even when the two manifest entries declare different formats.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SamePathAcrossFormats_IsDuplicate()
    {
        IReadOnlyDictionary<string, object?>[] manifests = [new Dictionary<string, object?> { ["manifest_path"] = "manifest" }];
        IReadOnlyDictionary<string, object?>[] entries = [Entry("AVRO"), Entry("ORC")];
        var snapshot = new IcebergSnapshot(1, "list", null);
        var files = IcebergTable.ReadDataFilesAsync(snapshot, Resolve, Decode, CancellationToken.None);
        await Assert.That(async () => await files.ToArrayAsync()).Throws<FormatException>();
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Decode(Stream stream, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return stream.ReadByte() == 0 ? manifests.ToAsyncEnumerable() : entries.ToAsyncEnumerable();
        }
    }

    /// <summary>Creates a live manifest entry with one fixed shared path.</summary>
    /// <param name="format">Declared file format.</param>
    /// <returns>Manifest record.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Entry(string format) => new()
    {
        ["status"] = 1,
        ["data_file"] = new Dictionary<string, object?> { ["file_path"] = "same.data", ["file_format"] = format, ["record_count"] = 0L, ["file_size_in_bytes"] = 0L },
    };

    /// <summary>Returns an independent stream identifying the list or manifest.</summary>
    /// <param name="path">Opaque source path.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Reader-owned stream.</returns>
    private static ValueTask<Stream> Resolve(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream([path == "list" ? (byte)0 : (byte)1]));
    }
}
