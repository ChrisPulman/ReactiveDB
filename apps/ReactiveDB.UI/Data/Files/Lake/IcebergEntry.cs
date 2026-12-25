// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>A file that belongs to an Iceberg snapshot.</summary>
/// <param name="Path">Location in the manifest.</param>
/// <param name="Format">Format name in the manifest, such as <c>PARQUET</c>.</param>
/// <param name="Content">Data rows, deleted positions or deleted values.</param>
/// <param name="Partition">Partition values, such as <c>year=2026</c>, or an empty string.</param>
/// <param name="Rows">Number of rows.</param>
/// <param name="Bytes">Size.</param>
/// <param name="Snapshot">Snapshot that added the file, or null.</param>
internal sealed record IcebergEntry(string Path, string Format, IcebergContent Content, string Partition, long Rows, long Bytes, long? Snapshot);
