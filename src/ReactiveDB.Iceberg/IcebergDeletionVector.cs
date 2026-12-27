// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Location of the deletion vector for one data file.</summary>
/// <param name="Path">Puffin file path.</param>
/// <param name="FileSize">Declared size of the Puffin file.</param>
/// <param name="DataPath">Data file whose rows are deleted.</param>
/// <param name="Offset">First byte of the blob.</param>
/// <param name="Size">Bytes of the blob.</param>
/// <param name="Cardinality">Number of deleted rows.</param>
/// <param name="Sequence">Data sequence number of the deletes.</param>
/// <param name="Partition">Partition of the deletes.</param>
internal sealed record IcebergDeletionVector(string Path, long FileSize, string DataPath, long Offset, long Size, long Cardinality, long Sequence, IcebergPartition Partition);
