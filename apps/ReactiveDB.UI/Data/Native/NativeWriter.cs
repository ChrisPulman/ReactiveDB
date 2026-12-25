// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Lets one writer at a time change a database, so that scripts, imports, edits and maintenance never conflict with each other.</summary>
internal sealed class NativeWriter : IAsyncDisposable
{
    /// <summary>Start of the message of a lost commit.</summary>
    private const string Conflict = "Transaction conflict.";

    /// <summary>Interval at which a waiting writer looks for an open transaction, in milliseconds.</summary>
    private const int WaitInterval = 200;

    /// <summary>Time during which a write runs again when writers outside the interface keep committing first.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Held by the current writer.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Stops writers when the database closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Signaled when the database closes.</summary>
    private readonly CancellationToken _closed;

    /// <summary>Open transaction, or null.</summary>
    private volatile NativeTransaction? _open;

    /// <summary>Whether the database is closing.</summary>
    private int _isClosing;

    /// <summary>Initializes a new instance of the <see cref="NativeWriter"/> class.</summary>
    internal NativeWriter() => _closed = _closing.Token;

    /// <summary>Gets or sets the reason why nothing can be written, or null.</summary>
    internal string? Refusal { get; set; }

    /// <summary>Gets or sets the transaction that holds the turn. Other writers fail instead of waiting for one that only the user can end.</summary>
    internal NativeTransaction? Open
    {
        get => _open;
        set => _open = value;
    }

    /// <summary>Stops the current writer and refuses later ones.</summary>
    /// <returns>Completion after the last change was stored or undone.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isClosing, 1) != 0)
        {
            return;
        }

        Refusal = "This database is closed.";
        await _closing.CancelAsync().ConfigureAwait(false);
        if (Open is { } transaction)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
        }

        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        _gate.Dispose();
        _closing.Dispose();
    }

    /// <summary>Waits for earlier writers.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A lease that lets the next writer in when it is disposed.</returns>
    /// <exception cref="InvalidOperationException">The database is read-only or closed, or a transaction waits for the user.</exception>
    internal async ValueTask<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        CheckAllowed();
        while (!await _gate.WaitAsync(WaitInterval, cancellationToken).ConfigureAwait(false))
        {
            CheckAllowed();
            if (Open is { IsWaiting: true })
            {
                throw new InvalidOperationException("Another tab has an open transaction on this database. Run COMMIT or ROLLBACK there first.");
            }
        }

        return new Lease(_gate);
    }

    /// <summary>Runs one write alone.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="write">Database operation. It runs again when a writer outside the interface commits first.</param>
    /// <param name="cancellationToken">Stops waiting or writing.</param>
    /// <returns>The operation result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<T> RunAsync<T>(Func<CancellationToken, ValueTask<T>> write, CancellationToken cancellationToken) => RunAsync(write, true, cancellationToken);

    /// <summary>Runs one write alone.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="write">Database operation.</param>
    /// <param name="repeats">Whether the operation can run again after a lost commit. Operations that read a stream cannot.</param>
    /// <param name="cancellationToken">Stops waiting or writing.</param>
    /// <returns>The operation result.</returns>
    internal async ValueTask<T> RunAsync<T>(Func<CancellationToken, ValueTask<T>> write, bool repeats, CancellationToken cancellationToken)
    {
        using var lease = await EnterAsync(cancellationToken).ConfigureAwait(false);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed);
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return await write(stopping.Token).ConfigureAwait(false);
            }
            catch (InvalidOperationException exception) when (repeats && IsConflict(exception) && Stopwatch.GetElapsedTime(started) < Patience)
            {
                stopping.Token.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>Recognizes a commit lost to another writer.</summary>
    /// <param name="exception">Database error.</param>
    /// <returns>Whether the same write can succeed on newer data.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsConflict(InvalidOperationException exception) => exception.Message.StartsWith(Conflict, StringComparison.Ordinal);

    /// <summary>Refuses writers of a database that cannot change.</summary>
    /// <exception cref="InvalidOperationException">The database is read-only or closed.</exception>
    private void CheckAllowed()
    {
        if (Refusal is { } refusal)
        {
            throw new InvalidOperationException(refusal);
        }
    }

    /// <summary>One turn to write.</summary>
    /// <param name="gate">Gate to open for the next writer.</param>
    private sealed class Lease(SemaphoreSlim gate) : IDisposable
    {
        /// <summary>Whether the turn has ended.</summary>
        private int _ended;

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0)
            {
                _ = gate.Release();
            }
        }
    }
}
