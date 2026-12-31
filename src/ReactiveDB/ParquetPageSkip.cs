// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A verified excluded flat data page retaining its original physical ordinals.</summary>
/// <param name="Offset">Byte offset within the column chunk.</param>
/// <param name="Length">Complete page length including header.</param>
/// <param name="FirstRow">Original first row ordinal.</param>
/// <param name="Rows">Number of flat values.</param>
internal readonly record struct ParquetPageSkip(int Offset, int Length, int FirstRow, int Rows);
