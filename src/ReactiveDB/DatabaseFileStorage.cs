// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Groups the staging writers and stable-storage barrier bound to one open database file.</summary>
/// <param name="WriteFile">Writer for unpublished payloads.</param>
/// <param name="WritePages">Writer for unpublished paged checkpoints.</param>
/// <param name="Barrier">Stable-storage barrier for staged files and directories.</param>
internal readonly record struct DatabaseFileStorage(
    Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> WriteFile,
    Func<string, ReadOnlyMemory<byte>, CancellationToken, ValueTask> WritePages,
    StorageBarrier Barrier);
