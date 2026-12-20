// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A live Parquet data file in the selected snapshot.</summary>
/// <param name="Path">Opaque caller resolver key.</param>
/// <param name="RecordCount">Declared row count.</param>
/// <param name="FileSize">Declared file size in bytes.</param>
[System.Diagnostics.DebuggerDisplay("{Path} ({RecordCount} rows)")]
public sealed record IcebergDataFile(string Path, long RecordCount, long FileSize);
