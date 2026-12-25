// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Holds background work until a test opens it.</summary>
internal sealed class Gate
{
    /// <summary>Completes when the gate opens.</summary>
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets the completion of the wait.</summary>
    internal Task Opened => _opened.Task;

    /// <summary>Lets the work continue.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Open() => _opened.SetResult();
}
