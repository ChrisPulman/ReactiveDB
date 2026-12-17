// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes the file footer without materializing data pages.</summary>
/// <param name="Version">The format version.</param>
/// <param name="RowCount">The total number of rows.</param>
/// <param name="RowGroupCount">The number of row groups.</param>
/// <param name="CreatedBy">The optional writer identification.</param>
/// <param name="ColumnCount">The number of leaf columns.</param>
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}, Columns = {ColumnCount}")]
public sealed record ParquetFileMetadata(int Version, long RowCount, int RowGroupCount, string? CreatedBy, int ColumnCount);
