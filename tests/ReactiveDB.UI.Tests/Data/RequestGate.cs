// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Stops requests until a test lets them pass.</summary>
internal sealed class RequestGate
{
    /// <summary>Ends when the requests can pass.</summary>
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether a request has arrived.</summary>
    private volatile bool _isReached;

    /// <summary>Gets a value indicating whether a request has arrived.</summary>
    internal bool IsReached => _isReached;

    /// <summary>Lets every request pass, also later ones.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Open() => _opened.TrySetResult();

    /// <summary>Lets every request fail, also later ones.</summary>
    /// <param name="error">Failure.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Fail(Exception error) => _opened.TrySetException(error);

    /// <summary>Waits until the gate is open.</summary>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>Completion when the request can continue.</returns>
    internal Task PassAsync(CancellationToken cancellationToken)
    {
        _isReached = true;
        return _opened.Task.WaitAsync(cancellationToken);
    }
}
