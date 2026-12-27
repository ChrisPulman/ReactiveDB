// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Translates preflight framing and truncated-input errors to sanitized authentication failures.</summary>
public sealed class ParquetEncryptedPreflightFailureTests
{
    /// <summary>Local parsed column encryption context.</summary>
    private const int EncryptionStateField = -1;

    /// <summary>Parsed column details field.</summary>
    private const int ColumnMetadataField = 3;

    /// <summary>Footer row groups field.</summary>
    private const int RowGroupsField = 4;

    /// <summary>Column compressed byte count field.</summary>
    private const int CompressedBytesField = 7;

    /// <summary>Column data-page offset field.</summary>
    private const int DataPageOffsetField = 9;

    /// <summary>First byte after file magic.</summary>
    private const int DataStart = sizeof(int);

    /// <summary>Reports authentication failures for invalid bounds and a truncated physical region.</summary>
    /// <param name="invalidBounds">Whether the metadata is invalid instead of the source being truncated.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SanitizesPreflightFailures(bool invalidBounds)
    {
        var column = new ParquetEncryptedColumn(static _ => new byte[16], ReadOnlyMemory<byte>.Empty, [], 0, 0, ParquetEncryptionAlgorithm.AesGcmV1, true);
        var detail = new Dictionary<int, object> { [CompressedBytesField] = invalidBounds ? -1L : 1L, [DataPageOffsetField] = (long)DataStart };
        var chunk = new Dictionary<int, object> { [EncryptionStateField] = column, [ColumnMetadataField] = detail };
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk } };
        var metadata = new Dictionary<int, object> { [RowGroupsField] = new List<object> { group } };
        await using var input = new MemoryStream(new byte[DataStart]);
        var error = await Assert.That(async () => await Parquet.AuthenticateFileModulesAsync(input, metadata, DataStart + 1, CancellationToken.None)).Throws<CryptographicException>();
        await Assert.That(error!.Message).IsEqualTo("ParquetAuthenticationFailed: file authentication failed.");
        await Assert.That(error.InnerException).IsNull();
    }
}
