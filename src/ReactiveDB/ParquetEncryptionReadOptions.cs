// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Provides the host credentials and file identity used to read encrypted Parquet.</summary>
[System.Diagnostics.DebuggerDisplay("{GetType().Name,nq}")]
public sealed class ParquetEncryptionReadOptions
{
    /// <summary>Gets the host callback that resolves file and column key metadata.</summary>
    public required ParquetKeyResolver KeyResolver { get; init; }

    /// <summary>Gets the expected file AAD prefix, including when the writer omitted it from the file.</summary>
    public ReadOnlyMemory<byte>? AadPrefix { get; init; }

    /// <summary>Gets the externally trusted SHA-256 of the complete file, required for AES_GCM_CTR_V1.</summary>
    public ReadOnlyMemory<byte>? ExpectedFileSha256 { get; init; }
}
