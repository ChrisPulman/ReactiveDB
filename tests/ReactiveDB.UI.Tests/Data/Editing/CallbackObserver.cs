// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Forwards values to a callback.</summary>
/// <typeparam name="T">Value type.</typeparam>
/// <param name="next">Callback.</param>
internal sealed class CallbackObserver<T>(Action<T> next) : IObserver<T>
{
    /// <inheritdoc/>
    public void OnCompleted()
    {
        // Tests watch only the values.
    }

    /// <inheritdoc/>
    public void OnError(Exception error) => throw error;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void OnNext(T value) => next(value);
}
