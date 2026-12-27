// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Controls the keys, file identity, and footer representation of encrypted Parquet.</summary>
[System.Diagnostics.DebuggerDisplay("{GetType().Name,nq}")]
public sealed class ParquetEncryptionWriteOptions
{
    /// <summary>Gets the host callback that resolves file and column key metadata.</summary>
    public required ParquetKeyResolver KeyResolver { get; init; }

    /// <summary>Gets the opaque retrieval metadata to write for the footer key.</summary>
    public ReadOnlyMemory<byte> FooterKeyMetadata { get; init; }

    /// <summary>Gets the callback that selects key metadata for a physical column path. A null result selects the footer key.</summary>
    public Func<IReadOnlyList<string>, ReadOnlyMemory<byte>?>? ColumnKeyMetadata { get; init; }

    /// <summary>Gets the modular encryption algorithm.</summary>
    public ParquetEncryptionAlgorithm Algorithm { get; init; }

    /// <summary>Gets a value indicating whether to encrypt the footer or write it in signed plaintext mode.</summary>
    public bool EncryptFooter { get; init; } = true;

    /// <summary>Gets the optional application-assigned file identity.</summary>
    public ReadOnlyMemory<byte> AadPrefix { get; init; }

    /// <summary>Gets a value indicating whether to record the AAD prefix in the file.</summary>
    public bool StoreAadPrefix { get; init; } = true;
}
