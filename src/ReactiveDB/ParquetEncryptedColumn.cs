// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Locates the key and module identity for an encrypted physical column.</summary>
/// <param name="Resolver">Host key callback.</param>
/// <param name="KeyMetadata">Key retrieval metadata.</param>
/// <param name="FileAad">The file identifier and optional prefix.</param>
/// <param name="RowGroup">Physical row group ordinal.</param>
/// <param name="Column">Physical column ordinal.</param>
/// <param name="Algorithm">File encryption algorithm.</param>
/// <param name="UsesFooterKey">Whether the column uses the footer key.</param>
internal sealed record ParquetEncryptedColumn(
    ParquetKeyResolver Resolver,
    ReadOnlyMemory<byte> KeyMetadata,
    byte[] FileAad,
    int RowGroup,
    int Column,
    ParquetEncryptionAlgorithm Algorithm,
    bool UsesFooterKey)
{
    /// <summary>Obtains the column key from the host resolver.</summary>
    /// <returns>The host-owned key span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlyMemory<byte> GetKey() => ParquetCrypto.ResolveKey(Resolver, KeyMetadata);

    /// <summary>Constructs module-specific additional authenticated data.</summary>
    /// <param name="module">The module kind.</param>
    /// <param name="page">The ordinal for data pages and headers.</param>
    /// <returns>The module identity bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte[] Aad(ParquetModule module, int page = 0) => ParquetCrypto.ModuleAad(FileAad, module, RowGroup, Column, page);
}
