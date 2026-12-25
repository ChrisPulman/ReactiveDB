// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.UI.Data;

/// <summary>Stops a SQLite statement when its token is canceled. The other providers observe the token themselves.</summary>
internal sealed class ProviderStop : IAsyncDisposable
{
    /// <summary>Seconds that a statement may still wait for a lock after it was canceled.</summary>
    private const int LockSeconds = 1;

    /// <summary>Time between two interruptions.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(20);

    /// <summary>Running command.</summary>
    private readonly SqliteCommand _command;

    /// <summary>Connection that runs the command.</summary>
    private readonly SqliteConnection _connection;

    /// <summary>Listens for cancellation.</summary>
    private readonly CancellationTokenRegistration _registration;

    /// <summary>Spaces the interruptions, or null until cancellation.</summary>
    private PeriodicTimer? _timer;

    /// <summary>Repeats the interruption, or null until cancellation.</summary>
    private Task? _interrupting;

    /// <summary>Initializes a new instance of the <see cref="ProviderStop"/> class.</summary>
    /// <param name="command">Command about to run.</param>
    /// <param name="connection">Its connection.</param>
    /// <param name="cancellationToken">Requests the stop.</param>
    private ProviderStop(SqliteCommand command, SqliteConnection connection, CancellationToken cancellationToken)
    {
        _command = command;
        _connection = connection;
        _registration = cancellationToken.UnsafeRegister(static state => ((ProviderStop)state!).Stop(), this);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _registration.DisposeAsync().ConfigureAwait(false);
        _timer?.Dispose();
        if (_interrupting is not null)
        {
            await _interrupting.ConfigureAwait(false);
        }
    }

    /// <summary>Watches a command when its provider needs help to stop.</summary>
    /// <param name="command">Command about to run.</param>
    /// <param name="cancellationToken">Requests the stop.</param>
    /// <returns>The watcher, or null when the provider observes the token.</returns>
    internal static ProviderStop? For(DbCommand command, CancellationToken cancellationToken) =>
        command is SqliteCommand { Connection: { } connection } sqlite && cancellationToken.CanBeCanceled ? new(sqlite, connection, cancellationToken) : null;

    /// <summary>Starts interrupting. An interruption between two steps is lost, so it repeats until the command ends.</summary>
    private void Stop()
    {
        _command.CommandTimeout = LockSeconds;
        SqliteNative.Interrupt(_connection);
        _timer = new(Interval);
        _interrupting = InterruptAsync(_timer);
    }

    /// <summary>Interrupts the connection until the timer is disposed.</summary>
    /// <param name="timer">Spaces the interruptions.</param>
    /// <returns>Completion after the command ended.</returns>
    private async Task InterruptAsync(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync(CancellationToken.None).ConfigureAwait(false))
        {
            SqliteNative.Interrupt(_connection);
        }
    }
}
