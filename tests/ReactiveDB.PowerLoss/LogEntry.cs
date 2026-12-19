// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.PowerLoss;

/// <summary>One block request in receive order.</summary>
/// <param name="Kind">Request kind.</param>
/// <param name="Offset">Byte offset on the virtual disk.</param>
/// <param name="Length">Byte length.</param>
/// <param name="DataOffset">Offset of the written bytes in the data file, or -1.</param>
/// <param name="Fua">Whether the write requested force unit access.</param>
internal readonly record struct LogEntry(LogKind Kind, long Offset, int Length, long DataOffset, bool Fua);
