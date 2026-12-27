// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves opaque Parquet key metadata to a host-owned AES key.</summary>
/// <param name="keyMetadata">The metadata recorded in the file, or empty metadata.</param>
/// <returns>A stable key buffer, or null when the key is unavailable.</returns>
public delegate ReadOnlyMemory<byte>? ParquetKeyResolver(ReadOnlyMemory<byte> keyMetadata);
