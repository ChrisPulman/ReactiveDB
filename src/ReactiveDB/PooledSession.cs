// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Reusable transport to one exact store, mode, principal and catalog generation.</summary>
internal sealed class PooledSession : IDisposable
{
    /// <summary>Current version of the host-owned store.</summary>
    private readonly Func<DatabaseSnapshot> _current;

    /// <summary>Host writer, including the file's mode and durability policy.</summary>
    private readonly Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

    /// <summary>Conservative generation covering every schema and role catalog publication.</summary>
    private readonly long _version;

    /// <summary>Activation generation for host-registered extensions.</summary>
    private readonly object _registrations;

    /// <summary>Initializes a new instance of the <see cref="PooledSession"/> class.</summary>
    /// <param name="database">Shared database.</param>
    /// <param name="principal">Host identity.</param>
    internal PooledSession(Database database, string? principal)
        : this(database, () => database.Current, database.WriteAsync, principal)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PooledSession"/> class.</summary>
    /// <param name="file">Shared file handle.</param>
    /// <param name="principal">Host identity.</param>
    internal PooledSession(DatabaseFile file, string? principal)
        : this(file, () => file.Current, file.WriteAsync, principal)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PooledSession"/> class.</summary>
    /// <param name="store">Underlying database handle.</param>
    /// <param name="current">Snapshot provider.</param>
    /// <param name="write">Storage writer.</param>
    /// <param name="principal">Host identity.</param>
    private PooledSession(
        ISqlReturningExecutor store,
        Func<DatabaseSnapshot> current,
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        string? principal)
    {
        Store = store;
        _current = current;
        _write = write;
        Principal = principal ?? DatabaseSqlSession.LocalOwner;
        var snapshot = current();
        _version = snapshot.Version;
        _registrations = snapshot.Extensions!.Dispatcher.CaptureStatement();
        _ = Gate.Writer.TryWrite(0);
    }

    /// <summary>Gets the underlying database handle for storage operations.</summary>
    internal ISqlReturningExecutor Store { get; }

    /// <summary>Gets the fixed principal.</summary>
    internal string Principal { get; }

    /// <summary>Gets the live snapshot.</summary>
    internal DatabaseSnapshot Current => _current();

    /// <summary>Gets a value indicating whether the policy, schema and registrations still match.</summary>
    internal bool IsCurrent => _version == Current.Version && ReferenceEquals(_registrations, Current.Extensions!.Dispatcher.CaptureStatement());

    /// <summary>Gets the reusable serialization gate for commands, cursor advances and reset.</summary>
    internal Channel<byte> Gate { get; } = Channel.CreateBounded<byte>(1);

    /// <summary>Gets the reusable registry of currently open readers.</summary>
    internal HashSet<IAsyncDisposable> Readers { get; } = [];

    /// <summary>Gets the current lease's private SQL state.</summary>
    internal PooledCatalog Catalog { get; private set; } = null!;

    /// <summary>Gets the current principal's execution surface.</summary>
    internal ISqlReturningExecutor Executor { get; private set; } = null!;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Clear();

    /// <summary>Creates a clean logical session and validates CONNECT before handing out the slot.</summary>
    internal void Open()
    {
        var catalog = new PooledCatalog(this);
        Catalog = catalog;
        Executor = SqlSecurityCatalog.IsOwner(Principal)
            ? new DatabaseConnection(Catalog)
            : new DatabaseSqlSession(Principal, () => catalog.Current, catalog.WriteAsync);
    }

    /// <summary>Severs all references to borrower state before reuse.</summary>
    internal void Clear()
    {
        Readers.Clear();
        Catalog = null!;
        Executor = null!;
    }

    /// <summary>Publishes a private write through the original host writer.</summary>
    /// <param name="write">Staged publication.</param>
    /// <param name="token">Commit cancellation.</param>
    /// <returns>Published version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken token) => _write(write, token);
}
