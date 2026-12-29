// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds an attached database and its ownership policy.</summary>
internal sealed class SqlAttachedDatabase
{
    /// <summary>The attached file, when present.</summary>
    private readonly DatabaseFile? _file;

    /// <summary>Whether this attachment owns the file.</summary>
    private readonly bool _owned;

    /// <summary>Initializes a new instance of the <see cref="SqlAttachedDatabase"/> class.</summary>
    /// <param name="database">The borrowed database.</param>
    /// <param name="readOnly">Whether mutations are prohibited.</param>
    internal SqlAttachedDatabase(Database database, bool readOnly)
    {
        ReadOnly = readOnly;
        Executor = new(new PooledSession(database, null));
        Executor.State.Session.InitializeFrom(database.Current.Session);
    }

    /// <summary>Initializes a new instance of the <see cref="SqlAttachedDatabase"/> class.</summary>
    /// <param name="database">Explicit live table grants.</param>
    internal SqlAttachedDatabase(SqlLiveDatabase database)
        : this(new Database(), true) => Live = database;

    /// <summary>Initializes a new instance of the <see cref="SqlAttachedDatabase"/> class.</summary>
    /// <param name="database">The attached file.</param>
    /// <param name="readOnly">Whether mutations are prohibited.</param>
    /// <param name="owned">Whether the attachment owns the file.</param>
    internal SqlAttachedDatabase(DatabaseFile database, bool readOnly, bool owned)
    {
        _file = database;
        _owned = owned;
        ReadOnly = readOnly;
        Executor = new(new PooledSession(database, null));
        Executor.State.Session.InitializeFrom(database.Current.Session);
    }

    /// <summary>Initializes a new instance of the <see cref="SqlAttachedDatabase"/> class.</summary>
    /// <param name="catalog">Lease-local primary catalog.</param>
    internal SqlAttachedDatabase(PooledCatalog catalog) => Executor = catalog;

    /// <summary>Gets the current committed snapshot.</summary>
    internal DatabaseSnapshot Current => Executor.Current;

    /// <summary>Gets the optional read-only external table registry.</summary>
    internal SqlLiveDatabase? Live { get; }

    /// <summary>Gets a value indicating whether mutations are prohibited.</summary>
    internal bool ReadOnly { get; }

    /// <summary>Gets the SQL mutation executor.</summary>
    internal PooledCatalog Executor { get; }

    /// <summary>Resolves an explicitly granted live table, its metadata or a local snapshot relation.</summary>
    /// <param name="name">Qualified relation name.</param>
    /// <param name="snapshot">Captured local catalog.</param>
    /// <returns>The bound source.</returns>
    /// <exception cref="KeyNotFoundException">The live table is not granted.</exception>
    internal ISqlSource Resolve(string name, DatabaseSnapshot snapshot)
    {
        if (Live is not { } live)
        {
            return snapshot.ResolveSource(name);
        }

        if (live.Tables.TryGetValue(name, out var function))
        {
            return new SqlApplicationTableSource(function, []);
        }

        return name.StartsWith("information_schema.", StringComparison.OrdinalIgnoreCase)
            ? new SqlInformation(name, live.Metadata, snapshot.Sequences, snapshot.Definitions)
            : throw new KeyNotFoundException("The live table is not granted.");
    }

    /// <summary>Closes an owned file attachment.</summary>
    /// <returns>The asynchronous close operation, or a completed operation for a borrowed attachment.</returns>
    internal ValueTask CloseAsync() => _owned ? _file!.DisposeAsync() : ValueTask.CompletedTask;
}
