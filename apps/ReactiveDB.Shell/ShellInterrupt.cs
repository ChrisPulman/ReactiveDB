// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Shell;

/// <summary>Routes an interrupt to either the whole batch or the active terminal query.</summary>
/// <param name="interactive">Whether to return to a prompt after interruption.</param>
[System.Diagnostics.DebuggerDisplay("Interactive = {Interactive}")]
public sealed class ShellInterrupt(bool interactive) : IDisposable
{
    /// <summary>Batch lifetime.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Serializes renewal and signal receipt.</summary>
    private readonly Lock _gate = new();

    /// <summary>Current terminal query.</summary>
    private CancellationTokenSource _query = new();

    /// <summary>Gets whether the session has a terminal.</summary>
    public bool Interactive { get; } = interactive;

    /// <summary>Gets the batch lifetime.</summary>
    public CancellationToken Token => _lifetime.Token;

    /// <summary>Gets a fresh token when the previous query was cancelled.</summary>
    public CancellationToken QueryToken
    {
        get
        {
            lock (_gate)
            {
                if (_query.IsCancellationRequested)
                {
                    _query.Dispose();
                    _query = new();
                }

                return _query.Token;
            }
        }
    }

    /// <summary>Interrupts the appropriate operation.</summary>
    public void Cancel()
    {
        lock (_gate)
        {
            (Interactive ? _query : _lifetime).Cancel();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _query.Dispose();
        _lifetime.Dispose();
    }
}
