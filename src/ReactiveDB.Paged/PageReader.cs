// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Paged;

/// <summary>Reads bytes at an absolute file position.</summary>
/// <param name="buffer">Receives the bytes.</param>
/// <param name="offset">Absolute file position.</param>
/// <param name="token">Cancels the read.</param>
/// <returns>Bytes read, or zero at the end of the file.</returns>
internal delegate ValueTask<int> PageReader(Memory<byte> buffer, long offset, CancellationToken token);
