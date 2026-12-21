// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds an attached database and its ownership policy.</summary>
internal sealed class SqlAttachedDatabase
{
    /// <summary>The borrowed in-memory database, when present.</summary>
    private readonly Database? _database;

    /// <summary>The attached file, when present.</summary>
    private readonly DatabaseFile? _file;

    /// <summary>Whether this attachment owns the file.</summary>
    private readonly bool _owned;

    /// <summary>Initializes a new instance of the <see cref="SqlAttachedDatabase"/> class.</summary>
    /// <param name="database">The borrowed database.</param>
    /// <param name="readOnly">Whether mutations are prohibited.</param>
    internal SqlAttachedDatabase(Database database, bool readOnly)
    {
        _database = database;
        ReadOnly = readOnly;
        Executor = database;
    }

    /// <summary>Initializes a new instance of the <see cref="SqlAttachedDatabase"/> class.</summary>
    /// <param name="database">The attached file.</param>
    /// <param name="readOnly">Whether mutations are prohibited.</param>
    /// <param name="owned">Whether the attachment owns the file.</param>
    internal SqlAttachedDatabase(DatabaseFile database, bool readOnly, bool owned)
    {
        _file = database;
        _owned = owned;
        ReadOnly = readOnly;
        Executor = database;
    }

    /// <summary>Gets the current committed snapshot.</summary>
    internal DatabaseSnapshot Current => _database is { } database ? database.Current : _file!.Current;

    /// <summary>Gets a value indicating whether mutations are prohibited.</summary>
    internal bool ReadOnly { get; }

    /// <summary>Gets the SQL mutation executor.</summary>
    internal ISqlReturningExecutor Executor { get; }

    /// <summary>Closes an owned file attachment.</summary>
    /// <returns>The asynchronous close operation, or a completed operation for a borrowed attachment.</returns>
    internal ValueTask CloseAsync() => _owned ? _file!.DisposeAsync() : ValueTask.CompletedTask;
}
