// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>A data file that belongs to a Delta Lake version.</summary>
/// <param name="Path">Path in the log.</param>
/// <param name="Partition">Values of the partition columns, such as <c>year=2026</c>.</param>
/// <param name="Bytes">Size in the log.</param>
/// <param name="Rows">Number of rows in the log, or null.</param>
/// <param name="Modified">Time of the last change, or null.</param>
/// <param name="Version">Version that added the file.</param>
internal sealed record DeltaFile(string Path, string Partition, long? Bytes, long? Rows, DateTimeOffset? Modified, long Version);
