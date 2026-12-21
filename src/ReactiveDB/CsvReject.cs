// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a rejected CSV record.</summary>
/// <param name="RecordNumber">One-based logical record number, including the header when present.</param>
/// <param name="FieldNumber">One-based number of the first missing, extra, or invalid field.</param>
/// <param name="Reason">Reason the record was rejected.</param>
[System.Diagnostics.DebuggerDisplay("Record = {RecordNumber}, Field = {FieldNumber}, Reason = {Reason}")]
public readonly record struct CsvReject(long RecordNumber, int FieldNumber, CsvRejectReason Reason);
