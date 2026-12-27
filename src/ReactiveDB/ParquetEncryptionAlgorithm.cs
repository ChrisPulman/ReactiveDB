// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parquet modular encryption algorithms.</summary>
public enum ParquetEncryptionAlgorithm
{
    /// <summary>Uses AES-GCM for metadata and page bodies.</summary>
    AesGcmV1 = 0,

    /// <summary>Uses AES-GCM for metadata and AES-CTR for page bodies.</summary>
    AesGcmCtrV1 = 1,
}
