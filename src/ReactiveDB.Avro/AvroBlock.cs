// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one encoded block in an Avro object container.</summary>
/// <param name="Offset">Absolute byte offset of the block record count.</param>
/// <param name="PayloadOffset">Absolute byte offset of the encoded payload.</param>
/// <param name="PayloadLength">Encoded payload size in bytes.</param>
/// <param name="FirstRecord">Zero-based ordinal of the first record.</param>
/// <param name="RecordCount">Number of records in the block.</param>
[System.Diagnostics.DebuggerDisplay("Offset = {Offset}, FirstRecord = {FirstRecord}, RecordCount = {RecordCount}")]
public readonly record struct AvroBlock(long Offset, long PayloadOffset, int PayloadLength, long FirstRecord, int RecordCount);
