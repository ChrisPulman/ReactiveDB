// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Serializes SQL writes through a bounded backlog without owning the executor.</summary>
[System.Diagnostics.DebuggerDisplay("Worker = {_worker.Status}")]
public sealed class SqlWriteQueue : ISqlExecutor, IAsyncDisposable
{
    /// <summary>The borrowed SQL executor.</summary>
    private readonly ISqlExecutor _executor;

    /// <summary>Accepted commands in admission order.</summary>
    private readonly Channel<Command> _commands;

    /// <summary>The single draining worker.</summary>
    private readonly Task _worker;

    /// <summary>Initializes a new instance of the <see cref="SqlWriteQueue"/> class.</summary>
    /// <param name="executor">Database or file whose lifetime remains with the caller.</param>
    /// <param name="capacity">Maximum pending commands, excluding the executing command.</param>
    public SqlWriteQueue(ISqlExecutor executor, int capacity)
    {
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _executor = executor;
        _commands = Channel.CreateBounded<Command>(new BoundedChannelOptions(capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });

        // A caller that suppresses flow must not inherit the constructor's context.
        using (ExecutionContext.SuppressFlow())
        {
            _worker = DrainAsync();
        }
    }

    /// <inheritdoc/>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        cancellationToken.ThrowIfCancellationRequested();
        using var context = ExecutionContext.Capture();
        var command = new Command(_executor, sql, context, cancellationToken);
        await using var registration = cancellationToken.UnsafeRegister(static state => ((Command)state!).Cancel(), command);
        try
        {
            await _commands.Writer.WriteAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            throw new ObjectDisposedException(nameof(SqlWriteQueue));
        }

        return await command.Task.ConfigureAwait(false);
    }

    /// <summary>Stops admission and awaits all accepted work without releasing the executor.</summary>
    /// <returns>Completion after the backlog drains.</returns>
    public async ValueTask DisposeAsync()
    {
        _ = _commands.Writer.TryComplete();
        await _worker.ConfigureAwait(false);
    }

    /// <summary>Executes each admitted command exactly once unless canceled before execution.</summary>
    /// <returns>The draining operation.</returns>
    private async Task DrainAsync()
    {
        while (await _commands.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            while (_commands.Reader.TryRead(out var command))
            {
                try
                {
                    if (!command.TryStart())
                    {
                        continue;
                    }

                    var affected = await command.ExecuteAsync().ConfigureAwait(false);
                    command.SetResult(affected);
                }
                catch (OperationCanceledException exception)
                {
                    command.SetCanceled(exception.CancellationToken);
                }
                catch (Exception exception)
                {
                    command.SetException(exception);
                }
            }
        }
    }

    /// <summary>A command and its independent completion.</summary>
    /// <param name="executor">Write target.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="context">Submitting reader's context before waiting for capacity.</param>
    /// <param name="token">Cancellation.</param>
    private sealed class Command(ISqlExecutor executor, string sql, ExecutionContext? context, CancellationToken token) : TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        /// <summary>Execution owns completion.</summary>
        private const int Running = 1;

        /// <summary>Pending cancellation owns completion.</summary>
        private const int Canceled = 2;

        /// <summary>Pending, executing, or canceled state.</summary>
        private int _state;

        /// <summary>Operation started synchronously by the context callback.</summary>
        private Task<long> _operation = null!;

        /// <summary>Starts the executor in the caller's context and restores the worker before it awaits the result.</summary>
        /// <returns>The operation for the worker to await.</returns>
        public Task<long> ExecuteAsync()
        {
            ExecutionContext.Run(context ?? ExecutionContext.Capture()!, static state => ((Command)state!).Start(), this);
            return _operation;
        }

        /// <summary>Atomically leaves the cancellable pending state.</summary>
        /// <returns>Whether execution should proceed.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool TryStart() => Interlocked.CompareExchange(ref _state, Running, 0) == 0;

        /// <summary>Cancels only while pending.</summary>
        public void Cancel()
        {
            if (Interlocked.CompareExchange(ref _state, Canceled, 0) == 0)
            {
                _ = TrySetCanceled(token);
            }
        }

        /// <summary>Invokes the executor once within the supplied context.</summary>
        private void Start() => _operation = executor.ExecuteSqlAsync(sql, token).AsTask();
    }
}
