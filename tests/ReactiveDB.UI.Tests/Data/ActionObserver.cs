// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Forwards versions to a callback.</summary>
/// <param name="next">Version callback.</param>
internal sealed class ActionObserver(Action<long> next) : IObserver<long>
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => next(0);

    /// <inheritdoc/>
    public void OnError(Exception error) => throw error;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void OnNext(long value) => next(value);
}
