// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Rejects Parquet modular encryption before any payload is decoded.</summary>
public static partial class Parquet
{
    /// <summary>FileMetaData encryption algorithm field identifier.</summary>
    private const int EncryptionAlgorithmField = 8;

    /// <summary>FileMetaData footer signing key metadata field identifier.</summary>
    private const int EncryptionFooterKeyField = 9;

    /// <summary>ColumnChunk crypto metadata field identifier.</summary>
    private const int EncryptionColumnCryptoField = 8;

    /// <summary>ColumnChunk encrypted column metadata field identifier.</summary>
    private const int EncryptionColumnMetadataField = 9;

    /// <summary>Gets the message used for every rejected encrypted Parquet file.</summary>
    internal static string EncryptionUnsupportedMessage => "ParquetEncryptionUnsupported: encrypted Parquet files cannot be read because modular decryption is not available.";

    /// <summary>Rejects an encrypted-footer file identified by its magic bytes.</summary>
    /// <param name="header">The leading four bytes.</param>
    /// <param name="trailer">The trailing four bytes.</param>
    /// <exception cref="NotSupportedException">The file uses an encrypted footer.</exception>
    internal static void RejectEncryptedMagic(ReadOnlySpan<byte> header, ReadOnlySpan<byte> trailer)
    {
        if (header.SequenceEqual("PARE"u8) || trailer.SequenceEqual("PARE"u8))
        {
            throw new NotSupportedException(EncryptionUnsupportedMessage);
        }
    }

    /// <summary>Rejects plaintext-footer metadata that declares encrypted columns.</summary>
    /// <param name="metadata">The decoded footer.</param>
    /// <exception cref="NotSupportedException">The footer declares encryption.</exception>
    internal static void RejectEncryptedMetadata(Dictionary<int, object> metadata)
    {
        if (metadata.ContainsKey(EncryptionAlgorithmField) || metadata.ContainsKey(EncryptionFooterKeyField)
            || (metadata.GetValueOrDefault(ReadValue4) is List<object> groups && groups.Exists(EncryptedGroup)))
        {
            throw new NotSupportedException(EncryptionUnsupportedMessage);
        }
    }

    /// <summary>Checks whether one row group contains an encrypted column chunk.</summary>
    /// <param name="group">The row group metadata.</param>
    /// <returns>Whether any column chunk declares encryption.</returns>
    private static bool EncryptedGroup(object group) =>
        group is Dictionary<int, object> row && row.GetValueOrDefault(1) is List<object> columns && columns.Exists(EncryptedColumn);

    /// <summary>Checks whether one column chunk declares encryption.</summary>
    /// <param name="column">The column chunk metadata.</param>
    /// <returns>Whether the chunk declares encryption.</returns>
    private static bool EncryptedColumn(object column) =>
        column is Dictionary<int, object> chunk && (chunk.ContainsKey(EncryptionColumnCryptoField) || chunk.ContainsKey(EncryptionColumnMetadataField));
}
